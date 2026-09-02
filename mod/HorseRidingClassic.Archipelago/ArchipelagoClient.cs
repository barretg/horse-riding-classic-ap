using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
// Fully qualifying this one inline would resolve against our own namespace
// (HorseRidingClassic.Archipelago.MultiClient...) rather than the library.
using Archipelago.MultiClient.Net.MessageLog.Messages;
using Archipelago.MultiClient.Net.Models;
using HorseRidingClassic.Archipelago.Data;
using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    public enum ApConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
    }

    /// <summary>
    /// The in-process Archipelago connection. There is no external client.
    /// </summary>
    /// <remarks>
    /// Every callback the library raises arrives on a socket thread. Nothing in
    /// here touches a Unity object directly: work is posted to a queue that
    /// <see cref="ApRuntime"/> drains from Update, because touching Unity from
    /// the socket thread crashes the game (PLAN.md section 2.2).
    /// <para>
    /// A fresh session is built for every connect attempt and thrown away on
    /// disconnect. That is what makes step 3 of the reconcile handshake free:
    /// a new session replays ReceivedItems from index 0, so the received state
    /// can only ever be the server's, never an accumulation of two connections.
    /// </para>
    /// </remarks>
    public static class ArchipelagoClient
    {
        const string GameName = "Horse Riding Classic";

        static readonly ConcurrentQueue<Action> MainThreadWork = new ConcurrentQueue<Action>();
        static readonly List<string> Messages = new List<string>();
        static readonly object MessageLock = new object();

        static ArchipelagoSession session;
        static DeathLinkService deathLink;
        static Thread worker;

        static string lastHost;
        static int lastPort;
        static string lastSlot;
        static string lastPassword;

        static bool wantConnection;
        static bool cleanDisconnect;
        static int reconnectAttempt;
        static float nextReconnectAt;

        public static ApConnectionState State { get; private set; }

        /// <summary>Human-readable status for the connect panel and the HUD.</summary>
        public static string Status { get; private set; } = "Not connected";

        public static string SlotName
        {
            get { return lastSlot; }
        }

        public static bool IsConnected
        {
            get { return State == ApConnectionState.Connected; }
        }

        public static DeathLinkService DeathLink
        {
            get { return deathLink; }
        }

        // ------------------------------------------------------------- connect

        public static void Connect(string host, int port, string slot, string password)
        {
            if (State == ApConnectionState.Connecting)
            {
                return;
            }

            if (string.IsNullOrEmpty(slot))
            {
                Status = "Set a slot name first";
                return;
            }

            lastHost = host;
            lastPort = port;
            lastSlot = slot;
            lastPassword = password;
            wantConnection = true;
            reconnectAttempt = 0;

            BeginConnect();
        }

        static void BeginConnect()
        {
            TearDownSession();

            State = ApConnectionState.Connecting;
            Status = "Connecting to " + lastHost + ":" + lastPort + "...";

            // TryConnectAndLogin blocks for up to eight seconds between its two
            // timeouts, which would be eight seconds of frozen game on the main
            // thread.
            worker = new Thread(ConnectWorker) { IsBackground = true, Name = "AP connect" };
            worker.Start();
        }

        static void ConnectWorker()
        {
            var host = lastHost;
            var port = lastPort;
            var slot = lastSlot;
            var password = string.IsNullOrEmpty(lastPassword) ? null : lastPassword;

            ArchipelagoSession attempt = null;
            LoginResult result = null;

            try
            {
                attempt = ArchipelagoSessionFactory.CreateSession(host, port);
                result = attempt.TryConnectAndLogin(
                    GameName,
                    slot,
                    ItemsHandlingFlags.AllItems,
                    new Version(0, 5, 0),
                    null,
                    null,
                    password);
            }
            catch (Exception error)
            {
                Post(() => FailConnect(error.Message));
                return;
            }

            if (result == null || !result.Successful)
            {
                var failure = result as LoginFailure;
                var reason = failure == null || failure.Errors == null || failure.Errors.Length == 0
                    ? "connection refused"
                    : string.Join("; ", failure.Errors);
                Post(() => FailConnect(reason));
                return;
            }

            var success = (LoginSuccessful)result;
            Post(() => CompleteConnect(attempt, success));
        }

        static void FailConnect(string reason)
        {
            TearDownSession();
            State = ApConnectionState.Disconnected;
            Status = "Connection failed: " + reason;
            Log("connect failed: " + reason);

            // A refusal is terminal for that attempt and never binds. Retrying a
            // wrong slot name or password in a loop only annoys the server
            // (PLAN.md section 3.4.5).
            wantConnection = false;
        }

        static void CompleteConnect(ArchipelagoSession newSession, LoginSuccessful login)
        {
            session = newSession;
            State = ApConnectionState.Connected;
            reconnectAttempt = 0;

            var seed = session.RoomState == null ? string.Empty : session.RoomState.Seed;
            var identity = new ApIdentity(seed, login.Team, login.Slot);
            var options = SlotOptions.FromSlotData(login.SlotData);

            Status = "Connected as " + lastSlot + " (" + identity + ")";
            Log("connected: " + identity);

            session.Socket.SocketClosed += OnSocketClosed;
            session.Socket.ErrorReceived += OnSocketError;
            session.Locations.CheckedLocationsUpdated += OnCheckedLocationsUpdated;
            session.MessageLog.OnMessageReceived += OnLogMessage;

            deathLink = session.CreateDeathLinkService();
            deathLink.OnDeathLinkReceived += OnDeathLinkReceived;
            if (options.DeathLink)
            {
                deathLink.EnableDeathLink();
            }

            ApSession.OnConnected(identity, lastSlot, options, login, session);
        }

        // ---------------------------------------------------------- disconnect

        public static void Disconnect()
        {
            wantConnection = false;
            cleanDisconnect = true;
            TearDownSession();
            State = ApConnectionState.Disconnected;
            Status = "Disconnected";
        }

        static void TearDownSession()
        {
            var current = session;
            session = null;
            deathLink = null;

            if (current == null)
            {
                return;
            }

            try
            {
                current.Socket.SocketClosed -= OnSocketClosed;
                current.Socket.ErrorReceived -= OnSocketError;
                current.Locations.CheckedLocationsUpdated -= OnCheckedLocationsUpdated;
                current.MessageLog.OnMessageReceived -= OnLogMessage;
                current.Socket.DisconnectAsync();
            }
            catch (Exception error)
            {
                Log("error while closing the session: " + error.Message);
            }
        }

        // --------------------------------------------------------- socket side

        static void OnSocketClosed(string reason)
        {
            Post(() =>
            {
                var wasClean = cleanDisconnect;
                cleanDisconnect = false;
                State = ApConnectionState.Disconnected;
                Status = "Disconnected: " + reason;
                Log("socket closed: " + reason);

                ApSession.OnDisconnected(wasClean);

                if (wantConnection)
                {
                    ScheduleReconnect();
                }
            });
        }

        static void OnSocketError(Exception error, string message)
        {
            Log("socket error: " + message);
        }

        /// <summary>
        /// The full received-items replay for this session, or null when there is
        /// no session. ItemApplier walks it by index rather than consuming a
        /// queue, so applying it twice cannot double count.
        /// </summary>
        public static ReadOnlyCollection<ItemInfo> ReceivedItems()
        {
            var current = session;
            return current == null ? null : current.Items.AllItemsReceived;
        }

        public static string ResolveItemName(ItemInfo item)
        {
            // The data package is the normal route, but the mod knows its own ids
            // and can name them without one, which keeps a cold cache from turning
            // an apple into a silent no-op.
            string name;
            if (AppleTable.ItemIdToName.TryGetValue(item.ItemId, out name))
            {
                return name;
            }

            return item.ItemName;
        }

        static void OnCheckedLocationsUpdated(ReadOnlyCollection<long> newChecks)
        {
            var copy = newChecks.ToArray();
            Post(() => ApSession.OnChecksAcknowledged(copy));
        }

        static void OnLogMessage(LogMessage message)
        {
            Log(message.ToString());
        }

        static void OnDeathLinkReceived(DeathLink death)
        {
            var source = death == null ? "somewhere" : death.Source;
            var cause = death == null ? null : death.Cause;
            Post(() => DeathLinkHandler.ReceiveDeath(source, cause));
        }

        // -------------------------------------------------------------- sending

        public static bool SendChecks(ICollection<long> locations)
        {
            var current = session;
            if (current == null || State != ApConnectionState.Connected || locations.Count == 0)
            {
                return false;
            }

            try
            {
                current.Locations.CompleteLocationChecksAsync(locations.ToArray());
                return true;
            }
            catch (Exception error)
            {
                Log("failed to send checks: " + error.Message);
                return false;
            }
        }

        public static void SendGoal()
        {
            var current = session;
            if (current == null || State != ApConnectionState.Connected)
            {
                return;
            }

            try
            {
                current.SetGoalAchieved();
                Log("goal reported to the server");
            }
            catch (Exception error)
            {
                Log("failed to report the goal: " + error.Message);
            }
        }

        public static void SendDeath(string cause)
        {
            var service = deathLink;
            if (service == null || State != ApConnectionState.Connected)
            {
                return;
            }

            try
            {
                service.SendDeathLink(new DeathLink(lastSlot, cause));
            }
            catch (Exception error)
            {
                Log("failed to send a death link: " + error.Message);
            }
        }

        /// <summary>
        /// The server's own record of checked locations for this slot. This is "S"
        /// in the reconcile handshake.
        /// </summary>
        public static HashSet<long> ServerCheckedLocations()
        {
            var current = session;
            if (current == null)
            {
                return new HashSet<long>();
            }

            return new HashSet<long>(current.Locations.AllLocationsChecked);
        }

        // --------------------------------------------------------- main thread

        static void ScheduleReconnect()
        {
            reconnectAttempt++;

            // 2, 4, 8, 16, 30, 30, ... seconds. Long enough not to hammer a
            // server that is down, short enough to catch a router hiccup.
            var delay = Mathf.Min(30f, Mathf.Pow(2f, Mathf.Min(reconnectAttempt, 5)));
            nextReconnectAt = Time.realtimeSinceStartup + delay;
            Status = "Reconnecting in " + Mathf.CeilToInt(delay) + "s (attempt " + reconnectAttempt + ")";
        }

        /// <summary>Drains queued socket work. Called once per frame from Update.</summary>
        public static void Pump()
        {
            Action work;
            while (MainThreadWork.TryDequeue(out work))
            {
                try
                {
                    work();
                }
                catch (Exception error)
                {
                    Log("error handling a packet: " + error);
                }
            }

            if (wantConnection
                && State == ApConnectionState.Disconnected
                && nextReconnectAt > 0f
                && Time.realtimeSinceStartup >= nextReconnectAt)
            {
                nextReconnectAt = 0f;
                BeginConnect();
            }
        }

        static void Post(Action work)
        {
            MainThreadWork.Enqueue(work);
        }

        // ------------------------------------------------------------ messages

        public static void Log(string message)
        {
            lock (MessageLock)
            {
                Messages.Add(message);
                if (Messages.Count > 200)
                {
                    Messages.RemoveRange(0, Messages.Count - 200);
                }
            }

            if (GameRefs.Log != null)
            {
                GameRefs.Log.LogInfo(message);
            }
        }

        public static string[] RecentMessages(int count)
        {
            lock (MessageLock)
            {
                var start = Math.Max(0, Messages.Count - count);
                var result = new string[Messages.Count - start];
                Messages.CopyTo(start, result, 0, result.Length);
                return result;
            }
        }
    }
}

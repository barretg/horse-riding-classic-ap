using System.Collections.Generic;
using HorseRidingClassic.Archipelago.Data;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Batches location checks and gets them to the server, eventually.
    /// </summary>
    /// <remarks>
    /// The durable record leads the network: every check is written to the
    /// sidecar and flushed before the packet goes out. While disconnected the
    /// send is simply skipped and the id stays in the sidecar's unsent set, which
    /// is the offline queue. There is no second queue to keep coherent
    /// (PLAN.md section 3.4.4).
    /// </remarks>
    public static class LocationSender
    {
        static readonly List<long> Pending = new List<long>();

        public static void SendApple(int saveId)
        {
            long location;
            if (!AppleTable.SaveIdToLocation.TryGetValue(saveId, out location))
            {
                if (GameRefs.Log != null)
                {
                    GameRefs.Log.LogWarning(
                        "apple save id " + saveId + " has no AP location; not sending a check");
                }

                return;
            }

            Queue(location, AppleTable.SaveIdToDisplayName.ContainsKey(saveId)
                ? AppleTable.SaveIdToDisplayName[saveId]
                : ("Apple " + saveId));
        }

        public static void SendCage(int index)
        {
            if (index < 0 || index >= AppleTable.CageCount)
            {
                return;
            }

            Queue(AppleTable.CageLocation(index), "Glue Factory Cage " + (index + 1));
        }

        public static void SendNpc(long location)
        {
            Queue(location, "talking to " + AppleTable.NpcLocationToDisplayName[location]);
        }

        static void Queue(long location, string description)
        {
            if (!SaveIsolation.RecordCheck(location))
            {
                return;
            }

            ArchipelagoClient.Log("checked " + description);
            Pending.Add(location);
        }

        /// <summary>
        /// Flushes the frame's batch. Called once per frame after the game has
        /// finished whatever it was doing, so several apples collected in one
        /// frame cost one packet.
        /// </summary>
        public static void Flush()
        {
            if (Pending.Count == 0)
            {
                SaveIsolation.FlushIfDirty();
                return;
            }

            // Durable first, then the wire.
            SaveIsolation.Flush();

            if (ArchipelagoClient.IsConnected)
            {
                ArchipelagoClient.SendChecks(Pending);
            }

            Pending.Clear();
        }

        /// <summary>
        /// Everything checked but not yet acknowledged, for the HUD and for the
        /// resend in the reconcile handshake.
        /// </summary>
        public static int PendingCount
        {
            get { return SaveIsolation.Sidecar.UnsentLocations.Count; }
        }
    }
}

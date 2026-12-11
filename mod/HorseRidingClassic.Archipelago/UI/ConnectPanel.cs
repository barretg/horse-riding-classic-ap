using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// The in-game connect window. This is what makes "no external client"
    /// pleasant rather than merely technically true (PLAN.md section 3.5).
    /// </summary>
    public static class ConnectPanel
    {
        static Rect window = new Rect(40f, 40f, 460f, 420f);
        static Vector2 logScroll;
        static string host;
        static string port;
        static string slot;
        static string password;
        static string notice;
        static bool initialised;

        public static void Open(string message)
        {
            notice = message;
            ApRuntime.SetPanelOpen(true);
        }

        public static void Draw(ref bool open)
        {
            EnsureFields();
            window = GUI.Window(0x48524341, window, DrawWindow, "Archipelago");

            // The window body cannot write to the caller's ref, so route the
            // close request through a field.
            if (closeRequested)
            {
                closeRequested = false;
                open = false;
            }
        }

        static bool closeRequested;

        static void EnsureFields()
        {
            if (initialised)
            {
                return;
            }

            initialised = true;
            host = ApConfig.Host.Value;
            port = ApConfig.Port.Value.ToString();
            slot = ApConfig.SlotName.Value;
            password = ApConfig.Password.Value;
        }

        static void DrawWindow(int id)
        {
            GUILayout.Label(ArchipelagoClient.Status);

            if (ApSession.ResetNotice != null)
            {
                GUILayout.Space(4f);
                GUILayout.Label(ApSession.ResetNotice);
                if (GUILayout.Button("Understood"))
                {
                    ApSession.ClearResetNotice();
                }

                GUILayout.Space(4f);
            }
            else if (!string.IsNullOrEmpty(notice))
            {
                GUILayout.Space(4f);
                GUILayout.Label(notice);
                GUILayout.Space(4f);
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Host", GUILayout.Width(70f));
            host = GUILayout.TextField(host ?? string.Empty);
            GUILayout.Label("Port", GUILayout.Width(34f));
            port = GUILayout.TextField(port ?? string.Empty, GUILayout.Width(64f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Slot", GUILayout.Width(70f));
            slot = GUILayout.TextField(slot ?? string.Empty);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Password", GUILayout.Width(70f));
            password = GUILayout.PasswordField(password ?? string.Empty, '*');
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();

            var connecting = ArchipelagoClient.State == ApConnectionState.Connecting;
            GUI.enabled = !connecting;
            if (GUILayout.Button(ArchipelagoClient.IsConnected ? "Reconnect" : "Connect"))
            {
                Commit();
                ArchipelagoClient.Connect(
                    ApConfig.Host.Value,
                    ApConfig.Port.Value,
                    ApConfig.SlotName.Value,
                    ApConfig.Password.Value);
            }

            GUI.enabled = ArchipelagoClient.IsConnected;
            if (GUILayout.Button("Disconnect"))
            {
                ArchipelagoClient.Disconnect();
            }

            GUI.enabled = true;
            if (GUILayout.Button("Close"))
            {
                closeRequested = true;
            }

            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            if (SaveIsolation.IsBound)
            {
                GUILayout.Label("Save: " + SaveIsolation.CurrentDirectory);
                GUILayout.Label(
                    "Checked " + SaveIsolation.Sidecar.CheckedLocations.Count
                    + " of " + ApState.Options.LocationCount + ", "
                    + LocationSender.PendingCount + " waiting to send");
            }
            else
            {
                GUILayout.Label(
                    "Not bound to a room yet. Connect once and the room picks the save file; "
                    + "after that you can keep playing offline.");
            }

            GUILayout.Space(6f);
            logScroll = GUILayout.BeginScrollView(logScroll, GUILayout.ExpandHeight(true));
            foreach (var line in ArchipelagoClient.RecentMessages(60))
            {
                GUILayout.Label(line);
            }

            GUILayout.EndScrollView();

            GUI.DragWindow(new Rect(0f, 0f, 10000f, 20f));
        }

        static void Commit()
        {
            notice = null;
            ApConfig.Host.Value = (host ?? string.Empty).Trim();
            ApConfig.SlotName.Value = (slot ?? string.Empty).Trim();
            ApConfig.Password.Value = password ?? string.Empty;

            int parsed;
            if (int.TryParse(port, out parsed) && parsed > 0 && parsed <= 65535)
            {
                ApConfig.Port.Value = parsed;
            }
            else
            {
                port = ApConfig.Port.Value.ToString();
            }
        }
    }
}

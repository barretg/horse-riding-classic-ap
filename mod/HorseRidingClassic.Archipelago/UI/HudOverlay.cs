using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// A corner indicator, because play continues while disconnected and the
    /// player has to be able to tell at a glance (PLAN.md section 3.5).
    /// </summary>
    public static class HudOverlay
    {
        static GUIStyle style;

        public static void Draw()
        {
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperRight };
            }

            var received = ApState.ReceivedApples;
            var next = ApState.Options.NextThreshold(received);
            var line = next < 0
                ? "Apples " + received + " (all gates open)"
                : "Apples " + received + " / " + next;

            if (ApState.RequireHorses)
            {
                line += "    Horses " + GameRefs.CagesFreed + " / " + GameRefs.CagesKnown;
            }

            string status;
            if (!SaveIsolation.IsBound)
            {
                status = "AP: not connected";
            }
            else if (ArchipelagoClient.IsConnected)
            {
                status = "AP: " + ArchipelagoClient.SlotName + " @ " + SaveIsolation.Identity.Seed;
            }
            else
            {
                var pending = LocationSender.PendingCount;
                status = pending > 0
                    ? "AP: offline, " + pending + " checks pending"
                    : "AP: offline";
            }

            if (DeathLinkHandler.Enabled && ApState.Options.DeathLinkAmnesty > 0)
            {
                status += "    DeathLink amnesty " + DeathLinkHandler.RemainingAmnesty;
            }

            var area = new Rect(Screen.width - 430f, 6f, 420f, 44f);
            var previous = GUI.color;

            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.Label(new Rect(area.x + 1f, area.y + 1f, area.width, area.height),
                line + "\n" + status, style);

            GUI.color = ArchipelagoClient.IsConnected || !SaveIsolation.IsBound
                ? Color.white
                : new Color(1f, 0.8f, 0.4f);
            GUI.Label(area, line + "\n" + status, style);
            GUI.color = previous;
        }
    }
}

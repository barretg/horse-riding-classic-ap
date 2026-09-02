using BepInEx.Configuration;
using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Credentials and behaviour toggles, in BepInEx/config/*.cfg.
    /// </summary>
    /// <remarks>
    /// Editable without launching the game, and BepInEx writes the file with
    /// these descriptions in it automatically (PLAN.md section 3.5).
    /// </remarks>
    public static class ApConfig
    {
        public static ConfigEntry<string> Host;
        public static ConfigEntry<int> Port;
        public static ConfigEntry<string> SlotName;
        public static ConfigEntry<string> Password;
        public static ConfigEntry<bool> ConnectOnStart;
        public static ConfigEntry<KeyCode> PanelKey;
        public static ConfigEntry<bool> ShowHud;
        public static ConfigEntry<bool> StrictServerAuthority;
        public static ConfigEntry<bool> ReplaceAppleArt;
        public static ConfigEntry<string> AppleArtFile;

        public static void Bind(ConfigFile config)
        {
            Host = config.Bind(
                "Connection", "Host", "archipelago.gg",
                "Server hostname. Leave the scheme off; wss is tried first and ws second.");

            Port = config.Bind(
                "Connection", "Port", 38281,
                "Server port, as shown on the room page.");

            SlotName = config.Bind(
                "Connection", "SlotName", "",
                "Your slot name in the multiworld, exactly as it appears in the yaml.");

            Password = config.Bind(
                "Connection", "Password", "",
                "Room password. Leave empty when the room has none.");

            ConnectOnStart = config.Bind(
                "Connection", "ConnectOnStart", false,
                "Attempt to connect as soon as the game finishes loading.");

            PanelKey = config.Bind(
                "Interface", "PanelKey", KeyCode.F1,
                "Toggles the connection panel.");

            ShowHud = config.Bind(
                "Interface", "ShowHud", true,
                "Show the received-apple and connection indicator overlay.");

            ReplaceAppleArt = config.Bind(
                "Interface", "ReplaceAppleArt", true,
                "Repaint the apples with the image named by AppleArtFile, if that file "
                + "is in this plugin's folder. Harmless when it is not: the game art is "
                + "used instead.");

            AppleArtFile = config.Bind(
                "Interface", "AppleArtFile", AppleSkin.DefaultFileName,
                "Image file to use for the apples, relative to this plugin's folder. "
                + "The shipped one is the Archipelago apple. The original game texture "
                + "is 1280x1025 with transparency; a replacement of any size keeps the "
                + "same on-screen size, because pixels-per-unit is scaled to match.");

            StrictServerAuthority = config.Bind(
                "Sync", "StrictServerAuthority", false,
                "Off (the default): on connect, checks the server does not know about "
                + "are resent, so offline progress lands and a lost write is repaired. "
                + "On: the server is treated as the whole truth and any local check it "
                + "does not have is discarded. Only turn this on if a room was rolled "
                + "back or regenerated under the same seed name, because it deletes "
                + "local progress rather than uploading it.");
        }
    }
}

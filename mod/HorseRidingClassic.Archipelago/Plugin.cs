using System;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Entry point. Binds config, applies the Harmony patches, and stands up the
    /// runtime object that owns every main-thread interaction.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.barretglass.hrc.archipelago";
        public const string PluginName = "Horse Riding Classic Archipelago";
        public const string PluginVersion = "0.2.0";

        internal static ManualLogSource Log;

        Harmony harmony;

        void Awake()
        {
            Log = Logger;
            GameRefs.Log = Logger;

            ApConfig.Bind(Config);

            try
            {
                if (!PatchSanity.Verify(Logger))
                {
                    return;
                }

                harmony = new Harmony(PluginGuid);
                harmony.PatchAll(typeof(Plugin).Assembly);
                Logger.LogInfo("patched " + harmony.GetPatchedMethods().Count() + " methods");
            }
            catch (Exception error)
            {
                Logger.LogError("failed to apply patches, the mod will not work: " + error);
                return;
            }

            ApRuntime.Create();
            Logger.LogInfo(PluginName + " " + PluginVersion + " ready");
            Logger.LogInfo("saves are redirected to " + SaveIsolation.RootDirectory);
        }

        void OnDestroy()
        {
            SaveIsolation.FlushIfDirty();

            if (harmony != null)
            {
                harmony.UnpatchSelf();
            }
        }
    }
}

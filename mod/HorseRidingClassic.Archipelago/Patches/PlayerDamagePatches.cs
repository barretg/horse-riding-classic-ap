using HarmonyLib;
using HorseRidingClassic.Source.SaveSystem;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// Detects a local death, for DeathLink.
    /// </summary>
    /// <remarks>
    /// Vanilla decides whether a collision is fatal inside OnCollisionEnter,
    /// behind a game-mode check and the invincibility flag, and says nothing about
    /// the outcome. Rather than re-deriving those conditions and risking
    /// disagreeing with them, this watches the one observable the method leaves
    /// behind: the death counter going up.
    /// </remarks>
    [HarmonyPatch(typeof(PlayerDamage))]
    public static class PlayerDamagePatches
    {
        static readonly AccessTools.FieldRef<PlayerDamage, IntSaveEntry> TotalDeathsRef =
            AccessTools.FieldRefAccess<PlayerDamage, IntSaveEntry>("totalDeaths");

        [HarmonyPrefix]
        [HarmonyPatch("OnCollisionEnter")]
        public static void OnCollisionEnterPrefix(PlayerDamage __instance, out int __state)
        {
            var deaths = TotalDeathsRef(__instance);
            __state = deaths == null ? -1 : deaths.Value;
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnCollisionEnter")]
        public static void OnCollisionEnterPostfix(PlayerDamage __instance, int __state)
        {
            if (__state < 0)
            {
                return;
            }

            var deaths = TotalDeathsRef(__instance);
            if (deaths != null && deaths.Value > __state)
            {
                DeathLinkHandler.OnLocalDeath();
            }
        }
    }
}

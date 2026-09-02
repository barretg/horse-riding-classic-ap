using System;
using HarmonyLib;
using HorseRidingClassic.Source.Common.ScriptableVariables;
using HorseRidingClassic.Source.GameModes;
using HorseRidingClassic.Source.SaveSystem;
using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// DeathLink, in both directions, with an amnesty counter.
    /// </summary>
    /// <remarks>
    /// The loop this has to avoid is the obvious one: a received death kills the
    /// player, the player dying sends a death, everyone bounces forever. Two
    /// things stop it. A received death never travels through the local death
    /// path that sends, because it is applied with <see cref="applyingRemoteDeath"/>
    /// set and the send is refused while that is true. And the library already
    /// drops the echo of the last DeathLink this client sent.
    /// <para>
    /// The amnesty counter deliberately counts only deaths the player caused. A
    /// death handed to you by someone else is not one of your lives.
    /// </para>
    /// </remarks>
    public static class DeathLinkHandler
    {
        static readonly AccessTools.FieldRef<PlayerDamage, IntSaveEntry> TotalDeathsRef =
            AccessTools.FieldRefAccess<PlayerDamage, IntSaveEntry>("totalDeaths");

        static readonly AccessTools.FieldRef<PlayerDamage, GameModeSaveEntry> GameModeRef =
            AccessTools.FieldRefAccess<PlayerDamage, GameModeSaveEntry>("gameMode");

        static readonly AccessTools.FieldRef<PlayerDamage, Vector3Variable> DeathPositionRef =
            AccessTools.FieldRefAccess<PlayerDamage, Vector3Variable>("deathPosition");

        static readonly AccessTools.FieldRef<PlayerDamage, GameEvent> PlayerDiedEventRef =
            AccessTools.FieldRefAccess<PlayerDamage, GameEvent>("playerDiedEvent");

        static bool applyingRemoteDeath;
        static float lastRemoteDeathAt = -999f;

        public static bool Enabled
        {
            get { return ApState.Options.DeathLink; }
        }

        /// <summary>
        /// Deaths still owed before the next one is broadcast. Zero means the next
        /// death goes out.
        /// </summary>
        public static int RemainingAmnesty
        {
            get
            {
                var remaining = ApState.Options.DeathLinkAmnesty
                                - SaveIsolation.Sidecar.DeathsSinceLastSend;
                return remaining < 0 ? 0 : remaining;
            }
        }

        // ------------------------------------------------------------- sending

        /// <summary>
        /// Called from the PlayerDamage patch once a local death has actually been
        /// registered by the game.
        /// </summary>
        public static void OnLocalDeath()
        {
            if (!Enabled || applyingRemoteDeath)
            {
                return;
            }

            var sidecar = SaveIsolation.Sidecar;
            sidecar.DeathsSinceLastSend++;
            SaveIsolation.MarkDirty();

            if (sidecar.DeathsSinceLastSend <= ApState.Options.DeathLinkAmnesty)
            {
                ArchipelagoClient.Log(
                    "death " + sidecar.DeathsSinceLastSend + " of "
                    + ApState.Options.DeathLinkAmnesty + " covered by amnesty; not sending");
                return;
            }

            sidecar.DeathsSinceLastSend = 0;
            SaveIsolation.Flush();

            var slot = ArchipelagoClient.SlotName;
            ArchipelagoClient.SendDeath(
                (string.IsNullOrEmpty(slot) ? "The rider" : slot) + " fell off the horse");
        }

        // ----------------------------------------------------------- receiving

        public static void ReceiveDeath(string source, string cause)
        {
            if (!Enabled)
            {
                return;
            }

            var text = string.IsNullOrEmpty(cause)
                ? "DeathLink from " + source
                : "DeathLink from " + source + ": " + cause;
            ArchipelagoClient.Log(text);

            if (!ApSession.InGame)
            {
                // Nothing to kill on the title screen, and queuing it to fire on
                // the next load would be a nasty surprise rather than a feature.
                return;
            }

            // Two deaths inside a second are one death as far as the player is
            // concerned, and the second would land on the death screen anyway.
            if (Time.realtimeSinceStartup - lastRemoteDeathAt < 2f)
            {
                return;
            }

            var player = UnityEngine.Object.FindAnyObjectByType<PlayerDamage>();
            if (player == null)
            {
                return;
            }

            var gameMode = GameModeRef(player);
            if (gameMode != null && !IsDeadlyMode(gameMode.Value))
            {
                // Horse Riding mode has no death to trigger. The APWorld forces
                // Classic whenever death_link is on, so this only fires for a save
                // that predates the option (PLAN.md section 2.8).
                ArchipelagoClient.Log("ignoring a DeathLink: this game mode has no deaths");
                return;
            }

            if (player.invincible)
            {
                return;
            }

            lastRemoteDeathAt = Time.realtimeSinceStartup;
            applyingRemoteDeath = true;
            try
            {
                var deathPosition = DeathPositionRef(player);
                if (deathPosition != null)
                {
                    deathPosition.Value = player.transform.position;
                }

                var totalDeaths = TotalDeathsRef(player);
                if (totalDeaths != null)
                {
                    totalDeaths.Value++;
                }

                GameRefs.Save();

                var died = PlayerDiedEventRef(player);
                if (died != null)
                {
                    died.Trigger();
                }
            }
            catch (Exception error)
            {
                if (GameRefs.Log != null)
                {
                    GameRefs.Log.LogError("failed to apply a DeathLink: " + error);
                }
            }
            finally
            {
                applyingRemoteDeath = false;
            }
        }

        /// <summary>
        /// The modes in which PlayerDamage actually kills. Mirrors the vanilla
        /// check rather than assuming, so a game update that adds a mode does not
        /// silently break the feature.
        /// </summary>
        public static bool IsDeadlyMode(GameMode mode)
        {
            return mode == GameMode.Classic
                   || mode == GameMode.ClassicPlus
                   || mode == GameMode.ClassicPlusPlus;
        }
    }
}

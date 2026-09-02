using System.Collections.Generic;
using HorseRidingClassic.Source.GameState;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Reloads the world when the save file underneath it changes.
    /// </summary>
    /// <remarks>
    /// The area scenes are loaded once at bootup and never unloaded again.
    /// <c>LoadMainMenu</c> only swaps the extra scenes, the scene profile is set
    /// once in <c>GameManager.Initialize</c>, and nothing in the game calls
    /// <c>ReloadAllScenes</c>. So every object in the world lives for the whole
    /// process, and anything a UnityEvent switched on or off stays that way
    /// across as many saves as the player loads.
    /// <para>
    /// In vanilla that is invisible, because a launch can only ever load one
    /// save. Here it is not. Objects driven by <c>EnabledIfBoolSaveEntry</c>
    /// restore themselves, since that component re-checks whenever its entry
    /// changes and loading a save sets every entry, but that covers only one half
    /// of most quests: the wizard is restored and the battle wizard is not, the
    /// free horse is restored and the running one is not, the crane hook closes
    /// and the open one stays. A scan of the scenes turned up more than a dozen
    /// such objects, of which the martyr's grate and the cage doors are the two
    /// that cost progress rather than looking odd.
    /// </para>
    /// <para>
    /// Reasserting each of those by hand would be a list to maintain and a list
    /// to be wrong about. Reloading the scenes is the same thing the game does at
    /// bootup, and it is exhaustive by construction. It runs only on a room
    /// change and only at the title screen, which is where the reset already puts
    /// the player.
    /// </para>
    /// </remarks>
    public static class SceneReset
    {
        static readonly List<AsyncOperation> Unloading = new List<AsyncOperation>();
        static bool pending;

        /// <summary>
        /// Whether a reload is in flight. Play is blocked while it is: the world
        /// is genuinely not there.
        /// </summary>
        public static bool Pending
        {
            get { return pending; }
        }

        /// <summary>
        /// Unloads the area scenes, to be reloaded as soon as they are gone.
        /// </summary>
        /// <remarks>
        /// Two passes rather than one because <c>SceneProfile.Load</c> skips any
        /// scene that is still in the loaded list, and <c>UnloadSceneAsync</c>
        /// does not take effect until the end of the frame. The game's own
        /// <c>ReloadAllScenes</c> asks for both in one go for that reason and
        /// unloads the world without putting it back, which is why this does not
        /// call it.
        /// </remarks>
        public static void Request()
        {
            if (pending)
            {
                return;
            }

            if (ApSession.InGame)
            {
                // Only ever from the title screen. The reset already routes
                // through it, and pulling the world out from under a running
                // level is the thing this class exists to avoid.
                return;
            }

            var manager = GameManager.Instance;
            if (manager == null)
            {
                return;
            }

            var profile = manager.SceneProfile;
            if (profile == null)
            {
                return;
            }

            Unloading.Clear();
            Unload(profile.activeScene);
            if (profile.alwaysLoaded != null)
            {
                foreach (var name in profile.alwaysLoaded)
                {
                    Unload(name);
                }
            }

            if (Unloading.Count == 0)
            {
                return;
            }

            pending = true;
            ArchipelagoClient.Log(
                "reloading the world for the new room (" + Unloading.Count + " scenes)");
        }

        static void Unload(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
            {
                return;
            }

            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName(sceneName);
            if (!scene.isLoaded)
            {
                return;
            }

            var operation = UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(sceneName);
            if (operation != null)
            {
                Unloading.Add(operation);
            }
        }

        /// <summary>Finishes the reload once the unloads are done. Called from Update.</summary>
        public static void Pump()
        {
            if (!pending)
            {
                return;
            }

            for (var index = 0; index < Unloading.Count; index++)
            {
                if (Unloading[index] != null && !Unloading[index].isDone)
                {
                    return;
                }
            }

            Unloading.Clear();
            pending = false;

            var manager = GameManager.Instance;
            if (manager == null)
            {
                ArchipelagoClient.Log(
                    "the world was unloaded but the game manager has gone; "
                    + "restart the game before playing");
                return;
            }

            // The game's own loader, so the profile bookkeeping and the active
            // scene end up exactly as they were at bootup.
            manager.SceneProfile.Load();
            ArchipelagoClient.Log("the world has been reloaded");
        }
    }
}

using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// The one persistent MonoBehaviour, and the only place Unity objects are
    /// touched on behalf of the network.
    /// </summary>
    /// <remarks>
    /// Everything the socket threads want to do is queued and drained here, in
    /// order, once a frame (PLAN.md section 2.2).
    /// </remarks>
    public class ApRuntime : MonoBehaviour
    {
        static ApRuntime instance;

        bool panelOpen;

        public static ApRuntime Instance
        {
            get { return instance; }
        }

        public static void Create()
        {
            if (instance != null)
            {
                return;
            }

            var host = new GameObject("HorseRidingClassic.Archipelago");
            DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            instance = host.AddComponent<ApRuntime>();
        }

        void Start()
        {
            ApState.Changed += OnStateChanged;

            if (ApConfig.ConnectOnStart.Value && !string.IsNullOrEmpty(ApConfig.SlotName.Value))
            {
                ConnectFromConfig();
            }
            else if (!SaveIsolation.IsBound)
            {
                panelOpen = true;
            }
        }

        void OnDestroy()
        {
            ApState.Changed -= OnStateChanged;
        }

        void Update()
        {
            // Order matters. Socket work first, so anything that arrived this
            // frame is visible to everything below it.
            ArchipelagoClient.Pump();
            ApSession.Pump();
            ItemApplier.SyncFromSession();

            // Re-assert derived state every frame. Each call is a comparison
            // against what the object already shows and a write only on a real
            // change, which is what makes it safe to do unconditionally.
            ItemApplier.RefreshWorld();

            // After the refresh, so a breeding that loads a new scene does it
            // with the world already in the state the items describe.
            ItemApplier.PumpBreeding();

            LocationSender.Flush();

            if (Input.GetKeyDown(ApConfig.PanelKey.Value))
            {
                panelOpen = !panelOpen;
            }
        }

        void OnGUI()
        {
            if (ApConfig.ShowHud.Value)
            {
                HudOverlay.Draw();
            }

            if (panelOpen || !SaveIsolation.IsBound || ApSession.ResetNotice != null)
            {
                ConnectPanel.Draw(ref panelOpen);
            }
        }

        static void OnStateChanged()
        {
            SaveIsolation.MarkDirty();
        }

        public static void ConnectFromConfig()
        {
            ArchipelagoClient.Connect(
                ApConfig.Host.Value,
                ApConfig.Port.Value,
                ApConfig.SlotName.Value,
                ApConfig.Password.Value);
        }

        public static void SetPanelOpen(bool open)
        {
            if (instance != null)
            {
                instance.panelOpen = open;
            }
        }
    }
}

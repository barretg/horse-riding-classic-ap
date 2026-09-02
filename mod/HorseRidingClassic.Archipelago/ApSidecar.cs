using System.Collections.Generic;
using Newtonsoft.Json;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// The mod's own record alongside each AP save, as Save1.apmeta.json.
    /// </summary>
    /// <remarks>
    /// Note what is absent: received items. Received state is rebuilt from the
    /// server on every connect, so there is no local number that can disagree
    /// with the room (PLAN.md section 3.4.1). What is here is either the mod's
    /// view of checked locations, which the reconcile handshake makes agree with
    /// the server, or state the server has no opinion about at all.
    /// </remarks>
    public class ApSidecar
    {
        [JsonProperty("identity")]
        public ApIdentity Identity = new ApIdentity();

        /// <summary>Display only, never a key. See ApIdentity.</summary>
        [JsonProperty("slotName")]
        public string SlotName = string.Empty;

        /// <summary>Slot data as received, so offline play is gated correctly.</summary>
        [JsonProperty("options")]
        public SlotOptions Options = new SlotOptions();

        /// <summary>AP location ids the mod believes the server has recorded.</summary>
        [JsonProperty("checkedLocations")]
        public HashSet<long> CheckedLocations = new HashSet<long>();

        /// <summary>
        /// Checked but not yet acknowledged. This is the offline queue: there is
        /// no second one to keep coherent (PLAN.md section 3.4.4).
        /// </summary>
        [JsonProperty("unsentLocations")]
        public HashSet<long> UnsentLocations = new HashSet<long>();

        /// <summary>AppleGroup GameObject names whose quest is done (section 2.6).</summary>
        [JsonProperty("questCompleted")]
        public HashSet<string> QuestCompleted = new HashSet<string>();

        [JsonProperty("goldenAppleTaken")]
        public bool GoldenAppleTaken;

        /// <summary>
        /// Whether the server has been told about the golden apple.
        /// </summary>
        /// <remarks>
        /// Separate from <see cref="GoldenAppleTaken"/> because the two can
        /// disagree for as long as the connection is down, and that gap is the
        /// only progress in the run with no natural retry. The apple can only be
        /// taken once, so the reconcile handshake resends the goal until this is
        /// true. An older sidecar has it false and resends once, which costs
        /// nothing: the status update is idempotent.
        /// </remarks>
        [JsonProperty("goalReported")]
        public bool GoalReported;

        /// <summary>
        /// Breeding cutscenes already played for this save.
        /// </summary>
        /// <remarks>
        /// The one piece of received-item bookkeeping that has to be persisted,
        /// and it is here rather than derived because it records what the player
        /// has been shown rather than what the server has sent. Received apples
        /// say how many horses are owed; this says how many have been handed
        /// over. The difference is the queue, so apples that arrived while the
        /// game was shut, in a menu, or disconnected are still owed on the next
        /// load instead of being silently forgotten.
        /// <para>
        /// Null means a save written before the queue existed, which is not the
        /// same as zero: those runs handed their horses out under the old
        /// one-per-sync rule and kept no count, so reading them as zero delivers
        /// the entire backlog at once on the first load after an update.
        /// <see cref="CreateFresh"/> is what a genuinely new save comes from, and
        /// it starts at zero.
        /// </para>
        /// </remarks>
        [JsonProperty("breedsDelivered")]
        public int? BreedsDelivered;

        /// <summary>
        /// Deaths since the last DeathLink was sent. Compared against
        /// death_link_amnesty; deaths caused by an incoming DeathLink never
        /// touch it.
        /// </summary>
        [JsonProperty("deathsSinceLastSend")]
        public int DeathsSinceLastSend;

        /// <summary>A sidecar for a save that has never had one, counters at zero.</summary>
        public static ApSidecar CreateFresh()
        {
            return new ApSidecar { BreedsDelivered = 0 };
        }

        [JsonIgnore]
        public bool HasAnyChecks
        {
            get { return CheckedLocations.Count > 0 || UnsentLocations.Count > 0; }
        }

        /// <summary>Everything the mod thinks is checked, sent or not. "L" in section 3.4.3.</summary>
        public HashSet<long> AllKnownChecks()
        {
            var all = new HashSet<long>(CheckedLocations);
            all.UnionWith(UnsentLocations);
            return all;
        }
    }
}

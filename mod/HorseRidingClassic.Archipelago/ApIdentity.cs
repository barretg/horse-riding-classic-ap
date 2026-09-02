using System;
using System.Text;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// What makes one Archipelago run distinct from another, for save purposes.
    /// </summary>
    /// <remarks>
    /// Host and port are deliberately excluded: moving a room to a new port, or
    /// switching from archipelago.gg to a LAN address, is the same run continuing
    /// and must keep its save. Slot name is excluded because it is display text,
    /// while the slot number is what the room is actually keyed on. Team is
    /// included because two teams over one seed are genuinely separate runs.
    /// See PLAN.md section 2.7.
    /// </remarks>
    public class ApIdentity : IEquatable<ApIdentity>
    {
        public string Seed = string.Empty;
        public int Team;
        public int Slot;

        public ApIdentity()
        {
        }

        public ApIdentity(string seed, int team, int slot)
        {
            Seed = seed ?? string.Empty;
            Team = team;
            Slot = slot;
        }

        /// <summary>The per-identity save directory name, safe for the filesystem.</summary>
        public string DirectoryName
        {
            get { return Sanitise(Seed) + "_T" + Team + "_P" + Slot; }
        }

        public bool Equals(ApIdentity other)
        {
            return other != null
                   && string.Equals(Seed, other.Seed, StringComparison.Ordinal)
                   && Team == other.Team
                   && Slot == other.Slot;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as ApIdentity);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = Seed == null ? 0 : Seed.GetHashCode();
                hash = (hash * 397) ^ Team;
                hash = (hash * 397) ^ Slot;
                return hash;
            }
        }

        public override string ToString()
        {
            return "seed " + Seed + ", team " + Team + ", slot " + Slot;
        }

        /// <summary>
        /// Keeps only characters that are safe in a directory name on every
        /// platform, and caps the length. Seed names are server-supplied, so this
        /// is the one place they touch the filesystem and the one place to be
        /// careful about it.
        /// </summary>
        static string Sanitise(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "unknown";
            }

            var builder = new StringBuilder(value.Length);
            foreach (var character in value)
            {
                var safe = char.IsLetterOrDigit(character) || character == '-' || character == '_';
                builder.Append(safe ? character : '-');
                if (builder.Length >= 64)
                {
                    break;
                }
            }

            var result = builder.ToString().Trim('-');
            return result.Length == 0 ? "unknown" : result;
        }
    }
}

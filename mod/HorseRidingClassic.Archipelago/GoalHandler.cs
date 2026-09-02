namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// The golden apple, and reporting the goal to the server.
    /// </summary>
    /// <remarks>
    /// Reaching the apple already proves the goal condition, because the grate is
    /// what enforces it and the apple is strictly behind the grate. The check here
    /// is defence in depth, not the gate (PLAN.md sections 1.8, 3.3).
    /// </remarks>
    public static class GoalHandler
    {
        public static void OnGoldenAppleCollected()
        {
            var sidecar = SaveIsolation.Sidecar;
            if (sidecar.GoldenAppleTaken)
            {
                return;
            }

            if (!ApState.AppleGoalMet)
            {
                // Should be unreachable: the martyr never appeared, so the grate
                // never opened. Worth a line in the log if it ever happens, since
                // it would mean the gate and the goal predicate disagree.
                ArchipelagoClient.Log(
                    "the golden apple was collected without the apple goal being met; "
                    + "reporting it anyway");
            }

            sidecar.GoldenAppleTaken = true;
            SaveIsolation.Flush();

            ArchipelagoClient.Log("goal complete: the golden apple is yours");
            ReportGoal();
        }

        /// <summary>
        /// Tells the server about a golden apple that has been taken, if it does
        /// not know already. Called on collection and again on every connect.
        /// </summary>
        public static void ReportGoal()
        {
            var sidecar = SaveIsolation.Sidecar;
            if (!sidecar.GoldenAppleTaken || sidecar.GoalReported)
            {
                return;
            }

            if (!ArchipelagoClient.SendGoal())
            {
                ArchipelagoClient.Log(
                    "the goal could not be reported while offline; it will be sent "
                    + "on the next connection");
                return;
            }

            sidecar.GoalReported = true;
            SaveIsolation.Flush();
        }
    }
}

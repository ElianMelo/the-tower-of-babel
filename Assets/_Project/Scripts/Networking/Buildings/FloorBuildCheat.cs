using TowerOfBabel.Cheats;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;

namespace TowerOfBabel.Networking.Buildings
{
    /// <summary>
    /// The four floor build cheats. Each targets the next unfinished floor: the entire floor builds every phase,
    /// and the structure, detail and interior cheats build only that phase. A phase is only released once every
    /// earlier phase on the floor is complete, so detail needs the structure and interior needs both.
    /// </summary>
    public static class FloorBuildCheat
    {
        public static bool IsFloorBuild(CheatCommand command) =>
            command is CheatCommand.BuildFloor or CheatCommand.BuildFloorStructure or CheatCommand.BuildFloorDetail
                or CheatCommand.BuildFloorInterior;

        public static TowerConstructionPhase? PhaseOf(CheatCommand command) => command switch
        {
            CheatCommand.BuildFloorStructure => TowerConstructionPhase.Structure,
            CheatCommand.BuildFloorDetail => TowerConstructionPhase.Detail,
            CheatCommand.BuildFloorInterior => TowerConstructionPhase.Interior,
            _ => null
        };

        private static string CommandLabel(TowerConstructionPhase phase) =>
            $"Instantly build floor {phase.ToString().ToLowerInvariant()}";

        public static bool TryResolve(ChunkManager chunks, CheatCommand command, out int floor, out string failure)
        {
            floor = -1; failure = null;
            if (chunks == null || !IsFloorBuild(command)) { failure = $"{command}: no tower in this scene."; return false; }
            int? active = chunks.ActiveConstructionFloor;
            if (!active.HasValue) { failure = "Every floor is already built."; return false; }
            floor = active.Value;
            if (PhaseOf(command) is not TowerConstructionPhase phase) return true;
            string name = phase.ToString().ToLowerInvariant();
            if (chunks.IsPhaseComplete(floor, phase))
            {
                failure = phase == TowerConstructionPhase.Interior
                    ? $"Floor {floor + 1} interior is already built."
                    : $"Floor {floor + 1} {name} is already built - use {CommandLabel(phase + 1)}.";
                return false;
            }
            if (!chunks.IsPhaseReleased(floor, phase))
            {
                var missing = chunks.GetFloorPhase(floor);
                failure = phase == TowerConstructionPhase.Interior
                    ? $"Floor {floor + 1} interior needs its structure and detail first - use {CommandLabel(missing)}."
                    : $"Floor {floor + 1} {name} needs its structure first - use {CommandLabel(missing)}.";
                return false;
            }
            return true;
        }
    }
}

namespace OpenVCO.Formats.Navigation
{
    /// <summary>
    /// Which grid constrains movement in a scene, shared by the server (validating every move) and the playerbots (planning
    /// around land) so both agree on what is open:
    /// <list type="bullet">
    /// <item>at sea: the scene's walk patch when it lies flat at sea level (the sailable water; 54 of the 55 sea scenes,
    /// including the open ocean 1000001-1000003), minus the cells under visible scene geometry above the waterline. Sea scenes without one (1000004) or whose walk patch is a raised deck
    /// (prologue 1900002 / 1900124) are not constrained.</item>
    /// <item>on land: the scene's walk patch. A sea-level walk patch (an island scene walked after coming ashore) and the
    /// coarse PATH-only grids are not used, so nothing is blocked there.</item>
    /// </list>
    /// The PATH grids are not used at sea: in sea scenes their [Path] frame does not line up with the water mesh (best
    /// agreement 75 % in 1024003, about 50 % on the open ocean, in every orientation).
    /// </summary>
    public static class SceneNavigation
    {
        /// <summary>The grid that bounds movement in the scene, or null when movement is not constrained there.</summary>
        public static NavGrid? ForMovement(string? clientPath, int sceneId, bool atSea, bool camps = true)
        {
            NavGrid? grid = NavGridCache.Get(clientPath, sceneId, camps);
            if (grid != null && grid.Source == NavGrid.RoomSource) return atSea || grid.OpenCells == 0 ? null : grid;
            if (grid == null || !grid.Source.StartsWith("walk_patch", System.StringComparison.Ordinal) || grid.OpenCells == 0) return null;
            return grid.IsWaterLevel == atSea ? grid : null;
        }

        /// <summary>
        /// The walk grid that bounds land monsters in a scene: the movement grid on land, else (an island scene walked at sea
        /// level, whose walk patch <see cref="ForMovement"/> leaves unconstrained for players) the walk patch grid itself; null
        /// without a walk patch.
        /// </summary>
        public static NavGrid? ForLand(string? clientPath, int sceneId, bool camps = true)
        {
            try
            {
                NavGrid? grid = ForMovement(clientPath, sceneId, atSea: false, camps);
                if (grid != null) return grid;
                NavGrid? raw = NavGridCache.Get(clientPath, sceneId, camps);
                return raw != null && raw.Source.StartsWith("walk_patch", System.StringComparison.Ordinal) && raw.OpenCells > 0 ? raw : null;
            }
            catch (System.Exception exception) when (exception is System.IO.IOException || exception is System.FormatException
                || exception is System.IO.InvalidDataException || exception is System.UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}

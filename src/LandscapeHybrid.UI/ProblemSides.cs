namespace LandscapeHybrid.UI;

/// <summary>
/// How a seam's two sides are described, in one place: the problem map and the 3D view name the same cells, the same
/// owner of each side, and give the same answer to "which mod does the edge follow if the cells are matched?".
/// </summary>
static class ProblemSides
{
    /// <summary>A plugin name, marked when that side is Skyrim, a DLC or Creation Club content rather than a mod.</summary>
    public static string Owner(string? plugin, bool baseGame) =>
        string.IsNullOrWhiteSpace(plugin) ? "(no plugin recorded)" : baseGame ? plugin + "  · base game" : plugin!;

    /// <summary>Where along the edge the step is and how much the ground around it moves, i.e. how visible it will look.</summary>
    public static string Info(ProblemMark m)
    {
        var info = new List<string>();
        if (m.Edge is { Length: > 0 } edge) info.Add($"{edge.ToLowerInvariant()} edge of ({m.X},{m.Y})");
        if (m.WorstVertex is { } vertex) info.Add($"worst at vertex {vertex} of 33");
        if (m.Roughness is { } rough) info.Add($"ground here varies by about {rough:F0} units");
        if (m.SamePlugin) info.Add("both sides are the same plugin");
        else if (m.ModVsBase) info.Add("one side is Bethesda terrain, the other a mod's edit of it");
        return string.Join(" · ", info);
    }

    /// <summary>False: the edge holds the mod whose terrain then covers it. Either way, only one cell is rewritten.</summary>
    static string Follows(ProblemMark m, bool moveFirst) =>
        moveFirst ? Owner(m.PluginB, m.PluginBBase) : Owner(m.PluginA, m.PluginABase);

    /// <summary>ManualSeamFixer pulls the FROM cell's edge onto the TO cell's, so afterwards that edge holds the TO cell's
    /// terrain: the fix leans toward the TO cell's plugin, and only the FROM cell is rewritten.</summary>
    public static string Lean(ProblemMark m, bool moveFirst) => moveFirst
        ? $"the edge follows {Follows(m, true)}, so ({m.X},{m.Y}) is rewritten and ({m.X2},{m.Y2}) is left alone."
        : $"the edge follows {Follows(m, false)}, so ({m.X2},{m.Y2}) is rewritten and ({m.X},{m.Y}) is left alone.";

    /// <summary>For a seam inside one mod's own terrain, either direction closes the step without involving another mod.</summary>
    public static string SamePluginNote(ProblemMark m) => m.SamePlugin
        ? $"Both sides are {Owner(m.PluginA, m.PluginABase)}: either way the step closes inside that mod's own terrain."
        : "";
}

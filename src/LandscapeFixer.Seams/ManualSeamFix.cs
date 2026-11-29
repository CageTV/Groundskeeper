// One seam repaired by hand from the problem map: "move the edge of cell (FromX,FromY) onto the edge of the cell
// next door at (ToX,ToY)". The two cells must touch (one grid square apart); the direction is derived from them, not
// stored, so a fix can never disagree with itself about which way it points.

namespace SeamFinder.Core;

public sealed record ManualSeamFix(string Worldspace, int FromX, int FromY, int ToX, int ToY)
{
    public override string ToString() => $"[{Worldspace}] ({FromX},{FromY}) -> ({ToX},{ToY})";
}

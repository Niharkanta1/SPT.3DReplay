namespace RaidReplay.Core;

/// <summary>Shapes on the ground. The client part compiles this file too, so it may use nothing of this project.</summary>
public static class Ground
{
    /// <summary>The outline around points: the corners in order, always with the same direction of turn. Empty for fewer than three.</summary>
    public static IReadOnlyList<(float X, float Z)> Outline(IEnumerable<(float X, float Z)> points)
    {
        (float X, float Z)[] sorted = [.. points.Distinct().Order()];
        if (sorted.Length < 3)
        {
            return [];
        }

        // One side from left to right, then the other one back.
        List<(float X, float Z)> lower = Side(sorted), upper = Side(sorted.Reverse());
        (float X, float Z)[] outline = [.. lower.SkipLast(1), .. upper.SkipLast(1)];
        return outline.Length < 3 ? [] : outline;
    }

    private static List<(float X, float Z)> Side(IEnumerable<(float X, float Z)> points)
    {
        var side = new List<(float X, float Z)>();
        foreach ((float X, float Z) point in points)
        {
            while (side.Count > 1 && Turn(side[^2], side[^1], point) <= 0)
            {
                side.RemoveAt(side.Count - 1);
            }

            side.Add(point);
        }

        return side;
    }

    private static float Turn((float X, float Z) a, (float X, float Z) b, (float X, float Z) c) => ((b.X - a.X) * (c.Z - a.Z)) - ((b.Z - a.Z) * (c.X - a.X));
}

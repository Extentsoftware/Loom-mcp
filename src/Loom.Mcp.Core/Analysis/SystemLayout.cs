namespace Loom.Mcp.Core.Analysis;

/// <summary>
/// Places systems in three dimensions: all push each other apart and linked ones pull together, more strongly the more
/// links they share. The same input always gives the same places, so the map does not move between visits.
/// </summary>
public static class SystemLayout
{
    private const int Steps = 250;

    public static IReadOnlyDictionary<string, (double X, double Y, double Z)> Place(IReadOnlyList<string> names, IReadOnlyList<MapLink> links)
    {
        var count = names.Count;
        var at = new double[count][];
        for (var i = 0; i < count; i++)
        {
            // Evenly over a sphere to start with.
            var y = 1 - ((i + 0.5) * 2 / count);
            var radius = Math.Sqrt(1 - (y * y));
            var angle = i * 2.39996;
            at[i] = [Math.Cos(angle) * radius, y, Math.Sin(angle) * radius];
        }

        var index = names.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => p.i, StringComparer.OrdinalIgnoreCase);
        var springs = links.Where(l => index.ContainsKey(l.From) && index.ContainsKey(l.To))
            .Select(l => (A: index[l.From], B: index[l.To], l.Count)).ToList();
        var strongest = springs.Count == 0 ? 1 : springs.Max(s => s.Count);

        for (var step = 0; step < Steps; step++)
        {
            var move = new double[count][];
            for (var i = 0; i < count; i++)
            {
                move[i] = [-at[i][0] * 0.05, -at[i][1] * 0.05, -at[i][2] * 0.05];
                for (var j = 0; j < count; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }

                    var square = Math.Max(0.05, Square(at[i], at[j]));
                    for (var d = 0; d < 3; d++)
                    {
                        move[i][d] += (at[i][d] - at[j][d]) * 0.12 / square;
                    }
                }
            }

            foreach (var (a, b, count_) in springs)
            {
                var pull = 0.05 + (0.3 * count_ / strongest);
                for (var d = 0; d < 3; d++)
                {
                    var delta = (at[b][d] - at[a][d]) * pull;
                    move[a][d] += delta;
                    move[b][d] -= delta;
                }
            }

            var cool = 0.1 * (1 - ((double)step / Steps));
            for (var i = 0; i < count; i++)
            {
                for (var d = 0; d < 3; d++)
                {
                    at[i][d] += Math.Clamp(move[i][d], -1, 1) * cool;
                }
            }
        }

        // Fill the frame: the furthest system sits at distance 1 on each axis.
        var scale = Enumerable.Range(0, 3).Select(d => Math.Max(0.001, at.Select(p => Math.Abs(p[d])).DefaultIfEmpty(0).Max())).ToArray();
        return names.Select((n, i) => (n, i)).ToDictionary(
            p => p.n,
            p => (at[p.i][0] / scale[0] * 0.8, at[p.i][1] / scale[1] * 0.65, at[p.i][2] / scale[2] * 0.55),
            StringComparer.OrdinalIgnoreCase);
    }

    private static double Square(double[] a, double[] b) =>
        ((a[0] - b[0]) * (a[0] - b[0])) + ((a[1] - b[1]) * (a[1] - b[1])) + ((a[2] - b[2]) * (a[2] - b[2]));
}

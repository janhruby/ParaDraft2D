namespace ParaDraft.Core;

/// <summary>
/// Dynamic uniform hash-grid spatial index for fast hit-testing, snapping, and frustum culling.
/// </summary>
public sealed class SpatialGridIndex<TId> where TId : notnull
{
    private const int MaxCellsPerEntry = 64;

    private readonly double _cellSize;
    private readonly Dictionary<(int X, int Y), List<TId>> _cells = new();
    private readonly Dictionary<TId, BoundingBox2D> _boundsById = new();
    private readonly HashSet<TId> _overflow = new();

    public SpatialGridIndex(double cellSizeMm = 50.0)
    {
        if (cellSizeMm <= Tolerances.GeoEps)
        {
            throw new ArgumentOutOfRangeException(nameof(cellSizeMm), "Cell size must be positive.");
        }
        _cellSize = cellSizeMm;
    }

    public int Count => _boundsById.Count;

    public void Clear()
    {
        _cells.Clear();
        _boundsById.Clear();
        _overflow.Clear();
    }

    public void Insert(TId id, BoundingBox2D bounds)
    {
        if (bounds.IsEmpty)
        {
            return;
        }

        if (_boundsById.ContainsKey(id))
        {
            Remove(id);
        }

        _boundsById[id] = bounds;
        var (minCx, minCy, maxCx, maxCy) = GetCellRange(bounds);
        long cellCount = (long)(maxCx - minCx + 1) * (maxCy - minCy + 1);
        if (cellCount > MaxCellsPerEntry)
        {
            _overflow.Add(id);
            return;
        }

        for (int cy = minCy; cy <= maxCy; cy++)
        {
            for (int cx = minCx; cx <= maxCx; cx++)
            {
                var key = (cx, cy);
                if (!_cells.TryGetValue(key, out var list))
                {
                    list = new List<TId>(4);
                    _cells[key] = list;
                }
                list.Add(id);
            }
        }
    }

    public void Update(TId id, BoundingBox2D newBounds)
    {
        Remove(id);
        Insert(id, newBounds);
    }

    public bool Remove(TId id)
    {
        if (!_boundsById.Remove(id, out var bounds))
        {
            return false;
        }

        if (_overflow.Remove(id))
        {
            return true;
        }

        var (minCx, minCy, maxCx, maxCy) = GetCellRange(bounds);
        for (int cy = minCy; cy <= maxCy; cy++)
        {
            for (int cx = minCx; cx <= maxCx; cx++)
            {
                var key = (cx, cy);
                if (_cells.TryGetValue(key, out var list))
                {
                    list.Remove(id);
                    if (list.Count == 0)
                    {
                        _cells.Remove(key);
                    }
                }
            }
        }

        return true;
    }

    public IReadOnlyList<TId> Query(BoundingBox2D region)
    {
        if (region.IsEmpty || _boundsById.Count == 0)
        {
            return [];
        }

        var seen = new HashSet<TId>();
        var results = new List<TId>();

        foreach (TId id in _overflow)
        {
            if (_boundsById.TryGetValue(id, out var b) && b.Intersects(region) && seen.Add(id))
            {
                results.Add(id);
            }
        }

        var (minCx, minCy, maxCx, maxCy) = GetCellRange(region);
        for (int cy = minCy; cy <= maxCy; cy++)
        {
            for (int cx = minCx; cx <= maxCx; cx++)
            {
                if (!_cells.TryGetValue((cx, cy), out var list))
                {
                    continue;
                }
                foreach (TId id in list)
                {
                    if (seen.Add(id) && _boundsById.TryGetValue(id, out var b) && b.Intersects(region))
                    {
                        results.Add(id);
                    }
                }
            }
        }

        return results;
    }

    public IReadOnlyList<TId> QueryPoint(Vec2 point, double radius) =>
        Query(BoundingBox2D.FromPoint(point).Expand(Math.Abs(radius)));

    private (int MinX, int MinY, int MaxX, int MaxY) GetCellRange(BoundingBox2D bounds) => (
        (int)Math.Floor(bounds.MinX / _cellSize),
        (int)Math.Floor(bounds.MinY / _cellSize),
        (int)Math.Floor(bounds.MaxX / _cellSize),
        (int)Math.Floor(bounds.MaxY / _cellSize)
    );
}

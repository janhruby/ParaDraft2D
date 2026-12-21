namespace ParaDraft.Solver;

internal sealed class UnionFind
{
    private readonly int[] _parent;
    private readonly int[] _rank;

    public UnionFind(int count)
    {
        _parent = new int[count];
        _rank = new int[count];
        for (int i = 0; i < count; i++)
        {
            _parent[i] = i;
        }
    }

    public int Find(int x)
    {
        int root = x;
        while (_parent[root] != root)
        {
            root = _parent[root];
        }
        while (_parent[x] != root)
        {
            int next = _parent[x];
            _parent[x] = root;
            x = next;
        }
        return root;
    }

    public bool Union(int a, int b)
    {
        int ra = Find(a);
        int rb = Find(b);
        if (ra == rb)
        {
            return false;
        }
        if (_rank[ra] < _rank[rb])
        {
            _parent[ra] = rb;
        }
        else if (_rank[ra] > _rank[rb])
        {
            _parent[rb] = ra;
        }
        else
        {
            _parent[rb] = ra;
            _rank[ra]++;
        }
        return true;
    }
}

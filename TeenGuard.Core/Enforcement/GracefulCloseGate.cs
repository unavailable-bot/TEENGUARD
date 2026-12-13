namespace TeenGuard.Core.Enforcement;

public sealed class GracefulCloseGate
{
    private readonly HashSet<string> _denied =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _requested =
        new(StringComparer.OrdinalIgnoreCase);

    public void UpdateDenied(
        IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        _denied.Clear();

        foreach (string path in paths)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                _denied.Add(path);
            }
        }

        _requested.IntersectWith(_denied);
    }

    public bool TryBegin(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        if (!_denied.Contains(path))
            return false;

        return _requested.Add(path);
    }

    public void Reset()
    {
        _denied.Clear();

        _requested.Clear();
    }
}
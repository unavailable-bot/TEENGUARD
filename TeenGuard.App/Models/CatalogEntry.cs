using System.IO;
using System.Windows.Media;

namespace TeenGuard.App.Models;

public sealed record CatalogEntry(
    string Name,
    string FilePath,
    string Publisher,
    string Source,
    ImageSource? Icon
)
{
    public string Executable =>
        Path.GetFileName(FilePath);

    public string Initial =>
        string.IsNullOrWhiteSpace(Name)
            ? "?"
            : Name[..1].ToUpperInvariant();
}
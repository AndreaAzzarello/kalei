using System.Text;
using Kalei.Core.Modules;

namespace Kalei.FakeWorker;

/// <summary>
/// The catalog the scripted Workers are checked against: the real manifest loader on a manifest of the one Module they declare
/// in their Hello (images 1.0.0, with PNG and WebP). No test double of the catalog exists any more (ticket 09a, criterion 6).
/// </summary>
internal static class FakeCatalog
{
    private const string Manifest = """
        {
          "id": "images", "version": "1.0.0", "protocol": 1, "worker": "Kalei.FakeWorker",
          "formats": {
            "png":  { "category": "image", "read": true, "write": true },
            "webp": { "category": "image", "read": true, "write": true }
          },
          "pairs": [
            { "from": "png", "to": "webp", "options": [] },
            { "from": "webp", "to": "png", "options": [] }
          ],
          "options": {}
        }
        """;

    public static ModuleCatalog Create() => new([ModuleManifestLoader.Parse(Encoding.UTF8.GetBytes(Manifest))]);
}

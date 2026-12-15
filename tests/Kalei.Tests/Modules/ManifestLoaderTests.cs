using System.Text;
using System.Text.Json.Nodes;
using Kalei.Core.Modules;
using Xunit;

namespace Kalei.Tests.Modules;

/// <summary>docs/module-manifest.md and S8: what a manifest may say, and what the loader refuses (built-in and Optional modules alike).</summary>
public sealed class ManifestLoaderTests
{
    private const string Valid = """
        {
          "id": "images",
          "version": "1.0.0",
          "protocol": 1,
          "worker": "Kalei.Worker.Builtin",
          "formats": {
            "png":  { "category": "image", "read": true, "write": true },
            "gif":  { "category": "image", "read": true, "write": false }
          },
          "pairs": [
            { "from": "gif", "to": "png", "options": ["quality", "mode", "label"] },
            { "from": "png", "to": "png", "options": [] }
          ],
          "options": {
            "quality": { "type": "int", "min": 1, "max": 100, "default": 82, "control": "slider", "label": "option.quality" },
            "maxSize": { "type": "int", "min": 16, "max": 16384, "control": "number", "label": "option.maxSize" },
            "strip":   { "type": "bool", "default": false, "control": "toggle", "label": "option.strip" },
            "mode":    { "type": "enum", "values": [ { "value": "a", "label": "option.mode.a" }, { "value": "b", "label": "option.mode.b" } ], "default": "a", "control": "dropdown", "label": "option.mode" },
            "label":   { "type": "string", "pattern": "^[a-z]{0,8}$", "maxLength": 8, "default": null, "control": "text", "label": "option.label" }
          }
        }
        """;

    private static readonly string[] s_withoutDefault = ["strip", "mode", "label", "maxSize"];

    private static ModuleManifest Load(string json) => ModuleManifestLoader.Parse(Encoding.UTF8.GetBytes(json));

    private static string Edit(Action<JsonObject> change)
    {
        var node = JsonNode.Parse(Valid)!.AsObject();
        change(node);
        return node.ToJsonString();
    }

    private static void AssertRejected(string json) => Assert.Throws<ManifestException>(() => Load(json));

    [Fact]
    public void A_valid_manifest_is_read()
    {
        var m = Load(Valid);

        Assert.Equal(("images", "1.0.0", 1), (m.Id, m.Version, m.Protocol));
        Assert.True(m.Formats["png"].Write);
        Assert.False(m.Formats["gif"].Write);
        Assert.Equal(["gif→png", "png→png"], m.Pairs.Select(p => $"{p.From}→{p.To}"));
        Assert.Equal(5, m.Options.Count);
        Assert.Null(m.Options["maxSize"].Default); // no "default" member: "not set"
        Assert.Null(m.Options["label"].Default); // "default": null is "not set" too
    }

    [Fact]
    public void An_Option_with_no_default_is_accepted_for_every_type()
    {
        var m = Load(Edit(o =>
        {
            var options = o["options"]!.AsObject();
            options["strip"]!.AsObject().Remove("default");
            options["mode"]!.AsObject().Remove("default");
            options["label"]!.AsObject().Remove("default");
        }));

        Assert.All(s_withoutDefault, key => Assert.Null(m.Options[key].Default));
    }

    [Fact]
    public void A_limits_field_is_rejected_whatever_its_value()
    {
        AssertRejected(Edit(o => o["limits"] = new JsonObject { ["pixels"] = 1 }));
        AssertRejected(Edit(o => o["limits"] = 5));
    }

    [Fact]
    public void An_unknown_field_is_rejected_at_every_level()
    {
        AssertRejected(Edit(o => o["extra"] = 1));
        AssertRejected(Edit(o => o["formats"]!["png"]!["extra"] = 1));
        AssertRejected(Edit(o => o["pairs"]![0]!["extra"] = 1));
        AssertRejected(Edit(o => o["options"]!["quality"]!["extra"] = 1));
        AssertRejected(Edit(o => o["options"]!["mode"]!["values"]![0]!["extra"] = 1));
    }

    [Fact]
    public void A_duplicate_key_is_rejected()
    {
        AssertRejected(Valid.Replace("\"protocol\": 1,", "\"protocol\": 1, \"protocol\": 1,", StringComparison.Ordinal));
        AssertRejected(Valid.Replace("\"gif\":  {", "\"png\":  {", StringComparison.Ordinal)); // two "png" formats
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"id\":null}")]
    public void Something_that_is_not_a_manifest_is_rejected(string json) => AssertRejected(json);

    [Fact]
    public void A_manifest_over_the_size_cap_is_rejected()
    {
        var big = Valid.Replace("\"worker\": \"Kalei.Worker.Builtin\",", "\"worker\": \"Kalei.Worker.Builtin\", \"pad\": \"" + new string('x', 300_000) + "\",", StringComparison.Ordinal);

        AssertRejected(big);
    }

    [Fact]
    public void A_required_member_that_is_null_or_missing_is_rejected()
    {
        AssertRejected(Edit(o => o["version"] = null));
        AssertRejected(Edit(o => o.Remove("pairs")));
        AssertRejected(Edit(o => o["formats"]!["png"]!.AsObject().Remove("read")));
    }

    [Theory]
    [InlineData("protocol", 2)]
    [InlineData("protocol", 0)]
    [InlineData("id", "Images")]
    [InlineData("id", "")]
    [InlineData("id", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 33
    [InlineData("version", "1.0")]
    [InlineData("version", "v1.0.0")]
    [InlineData("worker", "..\\evil")]
    [InlineData("worker", "")]
    public void Identity_fields_must_match_the_patterns_of_the_Hello(string field, object value)
    {
        AssertRejected(Edit(o => o[field] = JsonValue.Create(value)));
    }

    [Fact]
    public void A_pair_must_read_from_a_readable_Format_and_write_to_a_writable_one()
    {
        AssertRejected(Edit(o => o["pairs"]![0]!["from"] = "tiff")); // not declared
        AssertRejected(Edit(o => o["pairs"]![0]!["to"] = "gif")); // declared, read only
        AssertRejected(Edit(o => o["pairs"]![0]!["to"] = "tiff"));
        AssertRejected(Edit(o => o["pairs"]!.AsArray().Add(new JsonObject { ["from"] = "gif", ["to"] = "png", ["options"] = new JsonArray() }))); // twice
    }

    [Fact]
    public void A_pair_may_only_offer_Options_the_manifest_defines()
    {
        AssertRejected(Edit(o => o["pairs"]![0]!["options"]!.AsArray().Add("nope")));
    }

    [Fact]
    public void A_Format_needs_a_known_Category_and_a_valid_id()
    {
        AssertRejected(Edit(o => o["formats"]!["png"]!["category"] = "pictures"));
        AssertRejected(Edit(o => o["formats"]!.AsObject()["PNG"] = new JsonObject { ["category"] = "image", ["read"] = true, ["write"] = true }));
    }

    [Theory]
    [InlineData("quality", "min", 200)] // min above max
    [InlineData("quality", "default", 101)] // default out of range
    [InlineData("quality", "default", "x")] // wrong type
    [InlineData("quality", "type", "float")] // unknown type
    [InlineData("quality", "control", "toggle")] // control does not fit the type
    [InlineData("quality", "label", "")]
    [InlineData("label", "maxLength", 257)] // the IPC caps a Convert frame
    [InlineData("label", "pattern", "[")] // not a regex
    [InlineData("label", "default", "TOOLONGVALUE")] // does not match its pattern
    [InlineData("mode", "default", "c")] // not in values
    public void An_Option_that_breaks_the_type_system_is_rejected(string option, string field, object value)
    {
        AssertRejected(Edit(o => o["options"]![option]![field] = JsonValue.Create(value)));
    }

    [Fact]
    public void An_int_Option_needs_min_and_max_and_an_enum_needs_values()
    {
        AssertRejected(Edit(o => o["options"]!["quality"]!.AsObject().Remove("min")));
        AssertRejected(Edit(o => o["options"]!["mode"]!.AsObject().Remove("values")));
        AssertRejected(Edit(o => o["options"]!["mode"]!["values"] = new JsonArray()));
        AssertRejected(Edit(o => o["options"]!["label"]!.AsObject().Remove("maxLength")));
    }

    [Fact]
    public void The_message_of_a_rejection_holds_no_input_text()
    {
        var ex = Assert.Throws<ManifestException>(() => Load(Edit(o => o["worker"] = "C:\\secret\\place")));

        Assert.DoesNotContain("secret", ex.Message, StringComparison.Ordinal);
    }
}

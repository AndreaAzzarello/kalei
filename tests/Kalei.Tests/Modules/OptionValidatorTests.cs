using System.Text;
using System.Text.Json;
using Kalei.Core.Modules;
using Xunit;

namespace Kalei.Tests.Modules;

/// <summary>docs/module-manifest.md, "Options type system": the one check the Core and the Worker both run on the values of a pair.</summary>
public sealed class OptionValidatorTests
{
    private static readonly ModuleManifest s_manifest = ModuleManifestLoader.Parse(Encoding.UTF8.GetBytes("""
        {
          "id": "images", "version": "1.0.0", "protocol": 1, "worker": "Kalei.Worker.Builtin",
          "formats": { "png": { "category": "image", "read": true, "write": true }, "webp": { "category": "image", "read": true, "write": true } },
          "pairs": [
            { "from": "png", "to": "webp", "options": ["quality", "maxSize", "strip", "mode", "label"] },
            { "from": "webp", "to": "png", "options": ["strip"] }
          ],
          "options": {
            "quality": { "type": "int", "min": 1, "max": 100, "default": 82, "control": "slider", "label": "option.quality" },
            "maxSize": { "type": "int", "min": 16, "max": 16384, "control": "number", "label": "option.maxSize" },
            "strip":   { "type": "bool", "default": false, "control": "toggle", "label": "option.strip" },
            "mode":    { "type": "enum", "values": [ { "value": "a", "label": "x" }, { "value": "b", "label": "y" } ], "default": "a", "control": "dropdown", "label": "option.mode" },
            "label":   { "type": "string", "pattern": "^[a-z]{0,8}$", "maxLength": 8, "control": "text", "label": "option.label" }
          }
        }
        """));

    private static Dictionary<string, JsonElement> Values(params (string Key, string Json)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonDocument.Parse(v.Json).RootElement.Clone());

    [Fact]
    public void Nothing_set_gives_the_defaults_and_leaves_out_an_Option_that_has_none()
    {
        var resolved = OptionValidator.Resolve(s_manifest, "png", "webp", Values());

        Assert.NotNull(resolved);
        Assert.Equal(82, resolved["quality"].GetInt32());
        Assert.False(resolved["strip"].GetBoolean());
        Assert.Equal("a", resolved["mode"].GetString());
        Assert.False(resolved.ContainsKey("maxSize")); // omitted means "do nothing"
        Assert.False(resolved.ContainsKey("label"));
    }

    [Fact]
    public void A_set_value_wins_over_the_default_and_the_defaults_of_other_pairs_are_not_added()
    {
        var resolved = OptionValidator.Resolve(s_manifest, "png", "webp", Values(("quality", "50"), ("maxSize", "1024")))!;
        Assert.Equal((50, 1024), (resolved["quality"].GetInt32(), resolved["maxSize"].GetInt32()));

        var other = OptionValidator.Resolve(s_manifest, "webp", "png", Values())!;
        Assert.Equal(["strip"], other.Keys);
    }

    [Theory]
    [InlineData("quality", "0")]
    [InlineData("quality", "101")]
    [InlineData("quality", "-5")]
    [InlineData("quality", "82.5")]
    [InlineData("quality", "\"82\"")]
    [InlineData("quality", "true")]
    [InlineData("quality", "null")]
    [InlineData("maxSize", "15")]
    [InlineData("maxSize", "16385")]
    [InlineData("strip", "1")]
    [InlineData("strip", "\"true\"")]
    [InlineData("mode", "\"c\"")]
    [InlineData("mode", "1")]
    [InlineData("label", "\"ABC\"")]
    [InlineData("label", "\"abcdefghi\"")]
    [InlineData("label", "5")]
    public void A_value_out_of_range_or_of_the_wrong_type_is_refused(string key, string json)
    {
        Assert.Null(OptionValidator.Resolve(s_manifest, "png", "webp", Values((key, json))));
    }

    [Fact]
    public void A_key_the_pair_does_not_offer_or_the_manifest_does_not_know_is_refused()
    {
        Assert.Null(OptionValidator.Resolve(s_manifest, "webp", "png", Values(("quality", "50")))); // defined, but not for this pair
        Assert.Null(OptionValidator.Resolve(s_manifest, "png", "webp", Values(("sharpen", "1"))));
        Assert.Null(OptionValidator.Resolve(s_manifest, "png", "gif", Values())); // not a pair at all
    }

    [Fact]
    public void The_limits_of_a_value_are_inclusive()
    {
        Assert.NotNull(OptionValidator.Resolve(s_manifest, "png", "webp", Values(("quality", "1"), ("maxSize", "16"), ("label", "\"abcdefgh\""))));
        Assert.NotNull(OptionValidator.Resolve(s_manifest, "png", "webp", Values(("quality", "100"), ("maxSize", "16384"), ("label", "\"\""))));
    }
}

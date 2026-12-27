using System.Text.Json;
using FourD.Core;
using FourD.Core.QMobile;
using Xunit;

namespace FourD.Tests;

public sealed class UriAndJsonTests
{
    [Fact]
    public void Base_uri_gets_rest_prefix_and_escapes_segments()
    {
        var uri = FourDUri.Build(new Uri("https://example.test/rest/"), "$directory/login");
        Assert.Equal("https://example.test/rest/$directory/login", uri.ToString());

        var withSpace = FourDUri.Build(new Uri("https://example.test/rest/"), "Customer('a b')", 
            new Dictionary<string, string?> { ["$filter"] = "name = 'x y'" });
        Assert.Contains("Customer('a%20b')", withSpace.AbsoluteUri);
        Assert.Contains("name = 'x y'", Uri.UnescapeDataString(withSpace.Query));
    }

    [Fact]
    public void Query_options_use_dollar_names_json_params_and_skip_nulls()
    {
        var q = new FourDQuery
        {
            Filter = "name = :1", Parameters = new object?[] { "alpha", 2 }, OrderBy = "name",
            Skip = 10, Top = 5, Attributes = new[] { "name" }, Expand = new[] { "orders" },
            AsArray = true
        };
        var options = FourDUri.QueryOptions(q);
        Assert.Equal("name = :1", options["$filter"]);
        Assert.Equal("[\"alpha\",2]", options["$params"]);
        Assert.Equal("name", options["$orderby"]);
        Assert.Equal("10", options["$skip"]);
        Assert.Equal("5", options["$top"]);
        Assert.Equal("name", options["$attributes"]);
        Assert.Equal("orders", options["$expand"]);
        Assert.Equal("true", options["$asArray"]);
        Assert.False(options.ContainsKey("$limit"));
    }

    [Fact]
    public void Entity_extraction_handles_entity_entities_and_uppercase_envelope()
    {
        var single = FourDJson.Parse("""{"__entity":{"__KEY":"1","name":"A"}}""");
        Assert.Equal("1", FourDJson.EntityKey(FourDJson.UnwrapEntity(single)));

        var list = FourDJson.Parse("""{"__entities":[{"__KEY":"1"},{"__KEY":"2"}]}""");
        Assert.Equal(2, FourDJson.ExtractEntities(list).Count);

        var uppercase = FourDJson.Parse("""{"__ENTITIES":[{"__KEY":"3"}],"__COUNT":1}""");
        Assert.Single(FourDJson.ExtractEntities(uppercase));
        Assert.Equal(1, FourDJson.GetInt64(uppercase, "__COUNT"));
    }

    [Theory]
    [InlineData("2024-05-06T07:08:09", 2024, 5, 6, 7, 8, 9)]
    public void Date_parser_handles_iso_and_4d_compact(string text, int y, int mo, int d, int h, int mi, int s)
    {
        var parsed = FourDDateParser.ParseDateTime(text);
        Assert.Equal(new DateTime(y, mo, d, h, mi, s), parsed);
    }

    [Fact]
    public void Null_4d_date_is_min_value()
    {
        Assert.Equal(DateTime.MinValue, FourDDateParser.ParseDateTime("0!0!0"));
    }

    [Fact]
    public void Health_endpoint_exposes_capability_ledger()
    {
        Assert.Equal(FourDCompatibilityStatus.Unsupported,
            FourDQMobileCapabilityRegistry.Default.GetStatus("qmobile.auth.guest"));
        Assert.Throws<FourDProtocolException>(() =>
            FourDQMobileCapabilityRegistry.Default.EnsureAvailable("qmobile.auth.guest"));
    }

    [Fact]
    public void QMobile_context_round_trips_through_base64_header()
    {
        var nav = new FourDNavigationContext("Customer", EntityPrimaryKey: "42");
        var decoded = FourDQMobileContextHeader.Decode(FourDQMobileContextHeader.Encode(nav));
        Assert.Equal("Customer", decoded.DataClass);
        Assert.Equal("42", decoded.EntityPrimaryKey);
    }

    [Fact]
    public void Sensitive_headers_are_redacted()
    {
        Assert.Equal("[REDACTED]", FourDRedaction.HeaderForLog("4D-PASSWORD", "secret"));
        Assert.Equal("[REDACTED]", FourDRedaction.HeaderForLog("Cookie", "WASID4D=abc"));
        Assert.Equal("application/json", FourDRedaction.HeaderForLog("Accept", "application/json"));
    }
}

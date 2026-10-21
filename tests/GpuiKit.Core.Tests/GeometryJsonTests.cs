using System.Text.Json;
using GpuiKit.Core;

namespace GpuiKit.Core.Tests;

// geometry.rs has no #[test]s; these pin the serde wire format described in the task:
// Placement/Side as "top"/"left", Edges<T> as {"top","right","bottom","left"}.
public class GeometryJsonTests
{
    [Theory]
    [InlineData(Placement.Top, "\"top\"")]
    [InlineData(Placement.Bottom, "\"bottom\"")]
    [InlineData(Placement.Left, "\"left\"")]
    [InlineData(Placement.Right, "\"right\"")]
    public void PlacementRoundTrips(Placement value, string json)
    {
        Assert.Equal(json, JsonSerializer.Serialize(value));
        Assert.Equal(value, JsonSerializer.Deserialize<Placement>(json));
    }

    [Theory]
    [InlineData(Side.Left, "\"left\"")]
    [InlineData(Side.Right, "\"right\"")]
    public void SideRoundTrips(Side value, string json)
    {
        Assert.Equal(json, JsonSerializer.Serialize(value));
        Assert.Equal(value, JsonSerializer.Deserialize<Side>(json));
    }

    [Theory]
    [InlineData("\"Top\"")] // serde is case-sensitive: only "top"
    [InlineData("\"center\"")]
    [InlineData("0")]
    public void PlacementRejectsInvalidValues(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Placement>(json));
    }

    [Fact]
    public void EnumsSerializeInsideObjects()
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, Placement> { ["p"] = Placement.Bottom });
        Assert.Equal("{\"p\":\"bottom\"}", json);
    }

    [Fact]
    public void EdgesRoundTripWithSerdeFieldOrderAndNames()
    {
        var edges = new Edges<int> { Top = 1, Right = 2, Bottom = 3, Left = 4 };
        var json = JsonSerializer.Serialize(edges);

        Assert.Equal("{\"top\":1,\"right\":2,\"bottom\":3,\"left\":4}", json);
        Assert.Equal(edges, JsonSerializer.Deserialize<Edges<int>>(json));
    }

    [Fact]
    public void EdgesAllSetsEveryEdge()
    {
        Assert.Equal(
            new Edges<string> { Top = "x", Right = "x", Bottom = "x", Left = "x" },
            Edges<string>.All("x"));
    }

    [Fact]
    public void EdgesDeserializeIgnoresPropertyOrder()
    {
        var edges = JsonSerializer.Deserialize<Edges<double>>("{\"left\":4.5,\"bottom\":3,\"right\":2,\"top\":1}");
        Assert.Equal(new Edges<double> { Top = 1, Right = 2, Bottom = 3, Left = 4.5 }, edges);
    }

    [Fact]
    public void EdgesRequireAllFields()
    {
        // serde derive has no #[serde(default)] on fields, so a missing field is an error.
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Edges<int>>("{\"top\":1}"));
    }

    [Fact]
    public void PlacementHelpers()
    {
        Assert.True(Placement.Left.IsHorizontal());
        Assert.True(Placement.Top.IsVertical());
        Assert.Equal(Axis.Vertical, Placement.Bottom.Axis());
        Assert.Equal(Axis.Horizontal, Placement.Right.Axis());
        Assert.Equal("Top", Placement.Top.Display());
        Assert.True(Side.Left.IsLeft());
        Assert.True(Side.Right.IsRight());
    }

    [Fact]
    public void ListSettingsDefaultsToActiveHighlightAndUsesSnakeCase()
    {
        var settings = new ListSettings();
        Assert.True(settings.ActiveHighlight);
        Assert.Equal("{\"active_highlight\":true}", JsonSerializer.Serialize(settings));
        Assert.False(JsonSerializer.Deserialize<ListSettings>("{\"active_highlight\":false}")!.ActiveHighlight);
    }
}

using NSubstitute;
using ShadowVale.BLL.DTOs.Analytics;
using ShadowVale.BLL.Services;
using ShadowVale.DAL.Queries;
using ShadowVale.DAL.Repositories.Interfaces;
using Shouldly;

namespace ShadowVale.BLL.Tests.Services;

// The heat map comes with the map's nav graph so the cells can be read against the map itself
public class AnalyticsHeatmapMapTests
{
    private readonly IAnalyticsRepository _analytics = Substitute.For<IAnalyticsRepository>();
    private readonly IGameContentRepository _content = Substitute.For<IGameContentRepository>();

    private Task<HeatmapDto> Heatmap(string? navGraph, Guid? version = null)
    {
        _analytics.GetHeatmapAsync(Arg.Any<AnalyticsFilter>(), "map01", Arg.Any<IReadOnlyList<string>>(), 5, Arg.Any<CancellationToken>())
            .Returns([]);
        _content.GetMapNavGraphAsync(version, "map01", Arg.Any<CancellationToken>()).Returns(navGraph);
        return new AnalyticsService(_analytics, _content).GetHeatmapAsync(new HeatmapQuery { MapCode = "map01", ContentVersionId = version });
    }

    [Fact]
    public async Task Nodes_keep_world_x_and_z_and_each_edge_is_listed_once()
    {
        var map = (await Heatmap("""
            {"nodes":[
              {"id":10,"x":1.5,"y":8,"z":-2,"is_cover":true,"neighbors":[11,12]},
              {"id":11,"x":4,"y":8,"z":3,"is_cover":false,"neighbors":[10,99]},
              {"id":12,"x":-1,"y":8,"z":0,"neighbors":[10]},
              {"id":13,"x":"bad","z":0}
            ],"escape_routes":[12]}
            """)).Map!;

        map.Nodes.ShouldBe([new MapNodeDto(1.5, -2, true, false), new MapNodeDto(4, 3, false, false), new MapNodeDto(-1, 0, false, true)]);
        map.Edges.Select(e => (e[0], e[1])).ShouldBe([(0, 1), (0, 2)]);
    }

    [Fact]
    public async Task The_chosen_content_version_supplies_the_map()
    {
        var version = Guid.NewGuid();
        (await Heatmap("""{"nodes":[{"id":0,"x":0,"z":0,"neighbors":[]}]}""", version)).Map!.Nodes.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("""{"nodes":"wrong"}""")]
    [InlineData("not json")]
    public async Task A_missing_or_malformed_graph_leaves_the_heat_map_without_a_map(string? navGraph) =>
        (await Heatmap(navGraph)).Map.ShouldBeNull();
}

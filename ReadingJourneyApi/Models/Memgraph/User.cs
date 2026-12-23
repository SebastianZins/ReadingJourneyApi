using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.Memgraph;

public sealed class User : GraphNode
{
    public required string Name { get; set; }
    public required string Mail { get; set; }
}

namespace ReadingJourneyApi.Models.Base;

/// <summary>Defines the relationship type name stored in Memgraph.</summary>
public abstract class GraphRelationship(string name) : Entity
{
    /// <summary>Gets the exact name used in the Cypher relationship pattern.</summary>
    public string Name { get; } = name;
}

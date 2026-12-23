using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.Memgraph.Relationships;

/// <summary>Identifies the HAS_IN_LIBRARY relationship from a User to a LibraryItem.</summary>
public class HasInLibrary() : GraphRelationship("HAS_IN_LIBRARY");

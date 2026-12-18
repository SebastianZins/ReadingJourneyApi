public sealed class Session : ExpiringEntity
{
    public required Guid SecurityStamp { get; init; }
    public required string RefreshHash { get; set; }
    public bool Remember { get; init; }
    public long Limit { get; init; }
}

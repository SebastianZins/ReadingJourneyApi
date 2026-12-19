using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;

public sealed class MongoContext(IMongoDatabase database)
{
    static MongoContext()
    {
        BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        ConventionRegistry.Register("ReadingJourney", new ConventionPack { new CamelCaseElementNameConvention() }, t => typeof(Entity).IsAssignableFrom(t));
    }
    public IMongoCollection<T> Collection<T>(string name) where T : MongoEntity
    {
        return database.GetCollection<T>(name);
    }
}

using System;
using System.Diagnostics.CodeAnalysis;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.IdGenerators;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

namespace KafkaFlow.Retry.MongoDb.Model;

[ExcludeFromCodeCoverage]
internal static class DboConfigurations
{
    private static readonly object ClassMappingLock = new();

    internal static void TryAddIndexes(DbContext dbContext)
    {
        dbContext.RetryQueues.Indexes.CreateMany(
            new CreateIndexModel<RetryQueueDbo>[]
            {
                new(
                    Builders<RetryQueueDbo>.IndexKeys.Ascending(x => x.SearchGroupKey)
                ),
                new(
                    Builders<RetryQueueDbo>.IndexKeys.Ascending(x => x.QueueGroupKey),
                    new CreateIndexOptions { Unique = true }
                ),
                new(
                    Builders<RetryQueueDbo>.IndexKeys.Ascending(x => x.Status)
                ),
                new(
                    Builders<RetryQueueDbo>.IndexKeys.Descending(x => x.CreationDate)
                ),
                new(
                    Builders<RetryQueueDbo>.IndexKeys.Ascending(x => x.LastExecution)
                )
            }
        );

        dbContext.RetryQueueItems.Indexes.CreateMany(
            new CreateIndexModel<RetryQueueItemDbo>[]
            {
                new(
                    Builders<RetryQueueItemDbo>.IndexKeys.Ascending(x => x.RetryQueueId)
                ),
                new(
                    Builders<RetryQueueItemDbo>.IndexKeys.Ascending(x => x.Status)
                ),
                new(
                    Builders<RetryQueueItemDbo>.IndexKeys.Descending(x => x.SeverityLevel)
                ),
                new(
                    Builders<RetryQueueItemDbo>.IndexKeys.Ascending(x => x.Sort)
                )
            }
        );
    }

    internal static void RegisterClassMappings(GuidRepresentation guidRepresentation)
    {
        lock (ClassMappingLock)
        {
            VerifyClassMapping<RetryQueueDbo>(guidRepresentation, nameof(RetryQueueDbo.Id));
            VerifyClassMapping<RetryQueueItemDbo>(guidRepresentation, nameof(RetryQueueItemDbo.Id), nameof(RetryQueueItemDbo.RetryQueueId));

            BsonClassMap.TryRegisterClassMap<RetryQueueDbo>(cm =>
            {
                cm.AutoMap();
                cm.MapIdProperty(q => q.Id)
                    .SetIdGenerator(new GuidGenerator())
                    .SetSerializer(new GuidSerializer(guidRepresentation));
            });

            BsonClassMap.TryRegisterClassMap<RetryQueueItemDbo>(cm =>
            {
                cm.AutoMap();
                cm.MapIdProperty(q => q.Id)
                    .SetIdGenerator(new GuidGenerator())
                    .SetSerializer(new GuidSerializer(guidRepresentation));
                cm.MapMember(q => q.RetryQueueId).SetSerializer(new GuidSerializer(guidRepresentation));
            });

            // Class maps are process-wide; another caller may have registered one concurrently.
            VerifyClassMapping<RetryQueueDbo>(guidRepresentation, nameof(RetryQueueDbo.Id));
            VerifyClassMapping<RetryQueueItemDbo>(guidRepresentation, nameof(RetryQueueItemDbo.Id), nameof(RetryQueueItemDbo.RetryQueueId));
        }
    }

    private static void VerifyClassMapping<TDocument>(GuidRepresentation expected, params string[] memberNames)
    {
        if (!BsonClassMap.IsClassMapRegistered(typeof(TDocument)))
        {
            return;
        }

        var classMap = BsonClassMap.LookupClassMap(typeof(TDocument));
        foreach (var memberName in memberNames)
        {
            var serializer = classMap.GetMemberMap(memberName)?.GetSerializer() as GuidSerializer;
            if (serializer?.GuidRepresentation != expected)
            {
                throw new InvalidOperationException(
                    $"The MongoDB GUID representation for {typeof(TDocument).Name}.{memberName} is already configured " +
                    $"differently from {expected}. Retry providers in the same process must use the same representation " +
                    "and must be configured before their document types are used.");
            }
        }
    }
}
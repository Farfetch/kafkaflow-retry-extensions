using System;
using Dawn;
using KafkaFlow.Retry.Durable.Repository;
using KafkaFlow.Retry.MongoDb.Model;
using KafkaFlow.Retry.MongoDb.Repositories;
using MongoDB.Bson;
using MongoDB.Driver;

namespace KafkaFlow.Retry.MongoDb;

public sealed class MongoDbDataProviderFactory
{
    public DataProviderCreationResult TryCreate(MongoDbSettings mongoDbSettings)
    {
        Guard.Argument(mongoDbSettings)
            .NotNull(
                $"It is mandatory to configure the factory before creating new instances of {nameof(IRetryDurableQueueRepositoryProvider)}. Make sure the Config method is executed before the Create method.");
        try
        {
            var representation = mongoDbSettings.GuidRepresentation;
            if (representation == GuidRepresentation.Unspecified || !Enum.IsDefined(typeof(GuidRepresentation), representation))
            {
                throw new ArgumentOutOfRangeException(nameof(mongoDbSettings.GuidRepresentation),
                    "A valid GUID representation must be explicitly specified.");
            }

            var mongoClient = new MongoClient(mongoDbSettings.ConnectionString);
            var dbContext = new DbContext(mongoDbSettings, mongoClient);
            var databaseNamespace = new DatabaseNamespace(mongoDbSettings.DatabaseName);
            _ = new CollectionNamespace(databaseNamespace, mongoDbSettings.RetryQueueCollectionName);
            _ = new CollectionNamespace(databaseNamespace, mongoDbSettings.RetryQueueItemCollectionName);

            DboConfigurations.RegisterClassMappings(representation);
            DboConfigurations.TryAddIndexes(dbContext);
            return new DataProviderCreationResult(
                null,
                new RetryQueueDataProvider(
                    dbContext,
                    new RetryQueueRepository(dbContext),
                    new RetryQueueItemRepository(dbContext)),
                true);
        }
        catch (Exception ex)
        {
            return new DataProviderCreationResult(ex.ToString(), null, false);
        }
    }
}
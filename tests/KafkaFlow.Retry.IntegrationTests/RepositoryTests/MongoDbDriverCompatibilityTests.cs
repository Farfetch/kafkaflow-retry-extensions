using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using KafkaFlow.Retry.Durable.Common;
using KafkaFlow.Retry.Durable.Repository.Actions.Create;
using KafkaFlow.Retry.Durable.Repository.Actions.Read;
using KafkaFlow.Retry.Durable.Repository.Actions.Update;
using KafkaFlow.Retry.Durable.Repository.Model;
using KafkaFlow.Retry.IntegrationTests.Core.Storages;
using KafkaFlow.Retry.IntegrationTests.Core.Storages.Repositories;
using KafkaFlow.Retry.MongoDb;
using MongoDB.Bson;
using MongoDB.Driver;

namespace KafkaFlow.Retry.IntegrationTests.RepositoryTests;

public class MongoDbDriverCompatibilityTests
{
    private static GuidRepresentation TestGuidRepresentation => Enum.Parse<GuidRepresentation>(
        Environment.GetEnvironmentVariable("KAFKAFLOW_TEST_MONGODB_GUID_REPRESENTATION") ?? nameof(GuidRepresentation.CSharpLegacy));

    [Fact]
    public async Task QueueCanBeCheckedCreatedAndUpdated()
    {
        var connectionString = Environment.GetEnvironmentVariable("KAFKAFLOW_TEST_MONGODB_CONNECTION_STRING")
                               ?? "mongodb://localhost:27017";
        var databaseName = $"kafkaflow_retry_driver_test_{Guid.NewGuid():N}";
        var representation = TestGuidRepresentation;
        var repository = new MongoDbRepository(connectionString, databaseName, "RetryQueues", "RetryQueueItems", representation);

        try
        {
            var builder = new RetryDurableDefinitionBuilder();
            builder.WithMongoDbDataProvider(connectionString, databaseName, "RetryQueues", "RetryQueueItems", representation)
                .Should().BeSameAs(builder);

            var input = new RetryQueueBuilder().WithDefaultItem().BuildAsInput();
            var checkInput = new CheckQueueInput(input.Message, input.QueueGroupKey);

            (await repository.RetryQueueDataProvider.CheckQueueAsync(checkInput)).Status
                .Should().Be(CheckQueueResultStatus.DoesNotExist);

            (await repository.RetryQueueDataProvider.SaveToQueueAsync(input)).Status
                .Should().Be(SaveToQueueResultStatus.Created);
            (await repository.RetryQueueDataProvider.CheckQueueAsync(checkInput)).Status
                .Should().Be(CheckQueueResultStatus.Exists);

            (await repository.RetryQueueDataProvider.SaveToQueueAsync(input)).Status
                .Should().Be(SaveToQueueResultStatus.Added);

            var queue = await repository.GetAllRetryQueueDataAsync(input.QueueGroupKey);
            queue.Should().NotBeNull();
            queue.Status.Should().Be(RetryQueueStatus.Active);
            queue.Items.Should().HaveCount(2);
            queue.Items.Select(item => item.Message.Value).Should().OnlyContain(value => value.SequenceEqual(input.Message.Value));

            var database = new MongoClient(connectionString).GetDatabase(databaseName);
            var savedQueue = await database.GetCollection<BsonDocument>("RetryQueues")
                .Find(new BsonDocument()).SingleAsync();
            var savedItems = await database.GetCollection<BsonDocument>("RetryQueueItems")
                .Find(new BsonDocument()).ToListAsync();
            savedQueue["_id"].AsBsonBinaryData.Should().Be(new BsonBinaryData(queue.Id, representation));
            savedItems.Should().OnlyContain(item =>
                item["RetryQueueId"].AsBsonBinaryData.Equals(new BsonBinaryData(queue.Id, representation)));

            var otherRepresentation = representation == GuidRepresentation.Standard
                ? GuidRepresentation.CSharpLegacy
                : GuidRepresentation.Standard;
            var conflictingProvider = new MongoDbDataProviderFactory().TryCreate(new MongoDbSettings
            {
                ConnectionString = connectionString,
                DatabaseName = databaseName,
                RetryQueueCollectionName = "RetryQueues",
                RetryQueueItemCollectionName = "RetryQueueItems",
                GuidRepresentation = otherRepresentation
            });
            conflictingProvider.Success.Should().BeFalse();
            conflictingProvider.Message.Should().Contain("already configured");
        }
        finally
        {
            await repository.CleanDatabaseAsync();
        }
    }

    [Theory]
    [InlineData("connection", "connection string")]
    [InlineData("database", "databaseName")]
    [InlineData("queue", "collectionName")]
    [InlineData("item", "collectionName")]
    public async Task InvalidConfigurationDoesNotLockGuidRepresentation(string invalidSetting, string expectedError)
    {
        var connectionString = Environment.GetEnvironmentVariable("KAFKAFLOW_TEST_MONGODB_CONNECTION_STRING")
                               ?? "mongodb://localhost:27017";
        var databaseName = $"kafkaflow_retry_driver_test_{Guid.NewGuid():N}";
        var representation = TestGuidRepresentation;
        var otherRepresentation = representation == GuidRepresentation.Standard
            ? GuidRepresentation.CSharpLegacy
            : GuidRepresentation.Standard;
        var settings = new MongoDbSettings
        {
            ConnectionString = invalidSetting == "connection" ? "invalid" : connectionString,
            DatabaseName = invalidSetting == "database" ? "invalid.database" : databaseName,
            RetryQueueCollectionName = invalidSetting == "queue" ? "" : "RetryQueues",
            RetryQueueItemCollectionName = invalidSetting == "item" ? "" : "RetryQueueItems",
            GuidRepresentation = otherRepresentation
        };

        try
        {
            var failed = new MongoDbDataProviderFactory().TryCreate(settings);
            failed.Success.Should().BeFalse();
            failed.Message.Should().Contain(expectedError);

            var repository = new MongoDbRepository(connectionString, databaseName, "RetryQueues", "RetryQueueItems", representation);
            repository.RetryQueueDataProvider.Should().NotBeNull();
        }
        finally
        {
            await new MongoClient(connectionString).DropDatabaseAsync(databaseName);
        }
    }

    [Fact]
    public async Task ExistingGuidQueueCanBeReadAndExtended()
    {
        var connectionString = Environment.GetEnvironmentVariable("KAFKAFLOW_TEST_MONGODB_CONNECTION_STRING")
                               ?? "mongodb://localhost:27017";
        var databaseName = $"kafkaflow_retry_driver_test_{Guid.NewGuid():N}";
        var representation = TestGuidRepresentation;
        var repository = new MongoDbRepository(connectionString, databaseName, "RetryQueues", "RetryQueueItems", representation);

        try
        {
            var queueId = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
            var input = new RetryQueueBuilder().WithDefaultItem().BuildAsInput();
            var document = new BsonDocument
            {
                { "_id", new BsonBinaryData(queueId, representation) },
                { "CreationDate", new BsonDateTime(RetryQueueBuilder.DefaultDateTime) },
                { "LastExecution", new BsonDateTime(RetryQueueBuilder.DefaultDateTime) },
                { "QueueGroupKey", input.QueueGroupKey },
                { "SearchGroupKey", input.SearchGroupKey },
                { "Status", (int)RetryQueueStatus.Active }
            };

            var existingItemId = Guid.Parse("10213243-5465-7687-98a9-bacbdcedfe0f");
            var existingItem = new BsonDocument
            {
                { "_id", new BsonBinaryData(existingItemId, representation) },
                { "AttemptsCount", 0 },
                { "CreationDate", new BsonDateTime(RetryQueueBuilder.DefaultDateTime) },
                { "Description", "existing item" },
                { "LastExecution", BsonNull.Value },
                { "ModifiedStatusDate", BsonNull.Value },
                { "RetryQueueId", new BsonBinaryData(queueId, representation) },
                { "SeverityLevel", (int)SeverityLevel.Medium },
                { "Sort", 0 },
                { "Status", (int)RetryQueueItemStatus.Waiting },
                { "Message", new BsonDocument
                    {
                        { "Headers", new BsonArray() },
                        { "Key", new BsonBinaryData(new byte[] { 1 }) },
                        { "Offset", 0L },
                        { "Partition", 0 },
                        { "TopicName", "existing-topic" },
                        { "UtcTimeStamp", new BsonDateTime(RetryQueueBuilder.DefaultDateTime) },
                        { "Value", new BsonBinaryData(new byte[] { 2 }) }
                    }
                }
            };

            var database = new MongoClient(connectionString).GetDatabase(databaseName);
            await database.GetCollection<BsonDocument>("RetryQueues").InsertOneAsync(document);
            await database.GetCollection<BsonDocument>("RetryQueueItems").InsertOneAsync(existingItem);

            var checkInput = new CheckQueueInput(input.Message, input.QueueGroupKey);
            (await repository.RetryQueueDataProvider.CheckQueueAsync(checkInput)).Status
                .Should().Be(CheckQueueResultStatus.Exists);
            (await repository.RetryQueueDataProvider.SaveToQueueAsync(input)).Status
                .Should().Be(SaveToQueueResultStatus.Added);
            (await repository.RetryQueueDataProvider.UpdateItemStatusAsync(
                    new UpdateItemStatusInput(existingItemId, RetryQueueItemStatus.Done))).Status
                .Should().Be(UpdateItemResultStatus.Updated);

            var queue = await repository.GetAllRetryQueueDataAsync(input.QueueGroupKey);
            queue.Id.Should().Be(queueId);
            queue.Items.Should().HaveCount(2);
            queue.Items.Should().ContainSingle(item => item.Id == existingItemId &&
                                                       item.Description == "existing item" &&
                                                       item.Status == RetryQueueItemStatus.Done);
            queue.Items.Should().ContainSingle(item => item.Id != existingItemId && item.Message.Value.SequenceEqual(input.Message.Value));

            var savedItems = await database.GetCollection<BsonDocument>("RetryQueueItems")
                .Find(new BsonDocument()).ToListAsync();
            savedItems.Should().OnlyContain(item =>
                item["RetryQueueId"].AsBsonBinaryData.Equals(new BsonBinaryData(queueId, representation)));
        }
        finally
        {
            await repository.CleanDatabaseAsync();
        }
    }
}

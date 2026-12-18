using System.Diagnostics.CodeAnalysis;
using MongoDB.Bson;

namespace KafkaFlow.Retry.MongoDb;

[ExcludeFromCodeCoverage]
public class MongoDbSettings
{
    public string ConnectionString { get; set; }

    public string DatabaseName { get; set; }

    /// <summary>
    /// Gets or sets the required GUID representation used by the retry collections.
    /// </summary>
    public GuidRepresentation GuidRepresentation { get; set; }

    public string RetryQueueCollectionName { get; set; }

    public string RetryQueueItemCollectionName { get; set; }
}
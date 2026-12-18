using System;
using KafkaFlow.Retry.MongoDb;
using MongoDB.Bson;

namespace KafkaFlow.Retry.UnitTests.Repositories.MongoDb;

public class MongoDbDataProviderFactoryTests
{
    private readonly MongoDbDataProviderFactory _mongoDbDataProviderFactory = new();

    [Fact]
    public void MongoDbDataProviderFactory_TryCreate_ReturnsDataProviderCreationResult()
    {
        // Act
        var result = _mongoDbDataProviderFactory.TryCreate(new MongoDbSettings
        {
            GuidRepresentation = GuidRepresentation.CSharpLegacy
        });

        // Arrange
        result.Should().NotBeNull();
        result.Should().BeOfType(typeof(DataProviderCreationResult));
    }

    [Theory]
    [InlineData(GuidRepresentation.Unspecified)]
    [InlineData((GuidRepresentation)999)]
    public void MongoDbDataProviderFactory_TryCreate_InvalidGuidRepresentation_ReturnsError(GuidRepresentation representation)
    {
        var result = _mongoDbDataProviderFactory.TryCreate(new MongoDbSettings { GuidRepresentation = representation });

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("A valid GUID representation must be explicitly specified");
    }

    [Fact]
    public void MongoDbDataProviderFactory_TryCreate_WithoutGuidRepresentation_ReturnsError()
    {
        var result = _mongoDbDataProviderFactory.TryCreate(new MongoDbSettings());

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("A valid GUID representation must be explicitly specified");
    }

    [Fact]
    public void MongoDbDataProviderFactory_TryCreate_WithoutMongoDbSettings_ThrowsException()
    {
        // Act
        Action act = () => _mongoDbDataProviderFactory.TryCreate(null);

        // Arrange
        act.Should().Throw<ArgumentNullException>();
    }
}
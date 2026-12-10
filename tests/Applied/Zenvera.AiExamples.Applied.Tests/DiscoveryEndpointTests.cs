using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using Zenvera.AiExamples.Applied.Application.Discovery;
using Zenvera.AiExamples.Applied.Domain;
using Zenvera.AiExamples.Applied.Infrastructure.Persistence;

namespace Zenvera.AiExamples.Applied.Tests;

public sealed class DiscoveryEndpointTests
{
    private const string DiscoveryPath = "/api/product/discover";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    public async Task BlankQuestionReturnsBadRequestWithoutCallingDiscovery(string? question)
    {
        await using var host = new DiscoveryFactory();
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync(DiscoveryPath, new { question }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Discovery.Questions);
    }

    [Fact]
    public async Task ValidQuestionReturnsTheDiscoveryResult()
    {
        await using var host = new DiscoveryFactory();
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync(DiscoveryPath, new { question = "trail" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("A synthetic answer", payload.GetProperty("answer").GetString());
        var product = Assert.Single(payload.GetProperty("products").EnumerateArray());
        Assert.Equal("Trail Shoes", product.GetProperty("name").GetString());
        Assert.Equal("trail", Assert.Single(host.Discovery.Questions));
    }

    private sealed class DiscoveryFactory : WebApplicationFactory<global::Program>
    {
        private readonly SqliteConnection _catalog = new("Data Source=:memory:");

        public DiscoveryFactory() => _catalog.Open();

        public RecordingDiscovery Discovery { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Ai:Provider"] = "Mock" }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<CatalogDbContext>>();
                services.AddSingleton(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlite(_catalog).Options);
                services.RemoveAll<IProductDiscovery>();
                services.AddSingleton<IProductDiscovery>(Discovery);
            });
        }

        public override async ValueTask DisposeAsync()
        {
            try
            {
                await base.DisposeAsync();
            }
            finally
            {
                await _catalog.DisposeAsync();
            }
        }
    }

    private sealed class RecordingDiscovery : IProductDiscovery
    {
        public DiscoveryResult Result { get; } = new("A synthetic answer",
            [new Product { Id = 1, Name = "Trail Shoes", Description = "Synthetic catalog item.", Price = 40m }]);

        public List<string> Questions { get; } = [];

        public Task<DiscoveryResult> AskAsync(string question, CancellationToken cancellationToken = default)
        {
            Questions.Add(question);
            return Task.FromResult(Result);
        }
    }
}

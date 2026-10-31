namespace Doppelganger.HttpClient.Tests;

// Stands in for IHttpClientFactory, which would need Microsoft.Extensions.Http
public interface IApiClientFactory
{
    System.Net.Http.HttpClient CreateClient(string name);
}

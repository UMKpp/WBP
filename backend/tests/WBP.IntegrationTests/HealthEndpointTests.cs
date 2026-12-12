namespace WBP.IntegrationTests;

[TestClass]
public class HealthEndpointTests
{
    [TestMethod]
    public async Task HealthEndpointReturnsOk()
    {
        using var factory = new AuthTestHost();
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.GetAsync("/health");

        Assert.AreEqual(System.Net.HttpStatusCode.OK, response.StatusCode);
    }
}

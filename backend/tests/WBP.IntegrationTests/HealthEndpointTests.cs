namespace WBP.IntegrationTests;

[TestClass]
public class HealthEndpointTests
{
    [TestMethod]
    public async Task HealthEndpointReturnsOk()
    {
        using var factory = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health");

        Assert.AreEqual(System.Net.HttpStatusCode.OK, response.StatusCode);
    }
}

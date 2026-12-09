using Moq;

namespace WBP.UnitTests;

[TestClass]
public class MockingSetupTests
{
    [TestMethod]
    public void MoqCreatesAProxyForAnInterface()
    {
        var service = new Mock<IFormatProvider>();
        service.Setup(provider => provider.GetFormat(typeof(string))).Returns("WBP");

        Assert.AreEqual("WBP", service.Object.GetFormat(typeof(string)));
    }
}

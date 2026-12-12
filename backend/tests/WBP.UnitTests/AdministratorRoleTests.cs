using WBP.Application.Administration;

namespace WBP.UnitTests;

[TestClass]
public class AdministratorRoleTests
{
    [TestMethod]
    [DataRow(WbpRoles.Admin, WbpRoles.Employee, 1, true)]
    [DataRow(WbpRoles.Admin, WbpRoles.Manager, 2, false)]
    [DataRow(WbpRoles.Employee, WbpRoles.Manager, 1, false)]
    [DataRow(WbpRoles.Admin, WbpRoles.Admin, 1, false)]
    public void RoleChangeProtectsTheLastAdministrator(string currentRole, string requestedRole,
        int administratorCount, bool wouldRemoveLastAdministrator)
    {
        var currentRoles = new[] { currentRole };

        var result = WbpRoles.WouldRemoveLastAdministrator(currentRoles, requestedRole, administratorCount);

        Assert.AreEqual(wouldRemoveLastAdministrator, result);
    }
}

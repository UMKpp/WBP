using System.ComponentModel.DataAnnotations;
using WBP.Application.Administration;

namespace WBP.UnitTests;

[TestClass]
public class AdministrationQueryValidationTests
{
    [TestMethod]
    [DataRow(0, 20)]
    [DataRow(int.MaxValue, 20)]
    [DataRow(1, 0)]
    [DataRow(1, 101)]
    public void PaginationRejectsOutOfRangeValues(int page, int pageSize)
    {
        var query = new PageQuery { Page = page, PageSize = pageSize };

        var isValid = Validator.TryValidateObject(query, new ValidationContext(query), null, validateAllProperties: true);

        Assert.IsFalse(isValid);
    }

    [TestMethod]
    public void ResourceFilterRejectsNonPositiveCapacity()
    {
        var query = new ResourceQuery { MinimumCapacity = 0 };
        var errors = new List<ValidationResult>();

        var isValid = Validator.TryValidateObject(query, new ValidationContext(query), errors, validateAllProperties: true);

        Assert.IsFalse(isValid);
        CollectionAssert.Contains(errors.Single().MemberNames.ToArray(), nameof(ResourceQuery.MinimumCapacity));
    }

    [TestMethod]
    [DataRow("Admin", true)]
    [DataRow("Employee", true)]
    [DataRow("Manager", true)]
    [DataRow("SuperAdmin", false)]
    public void UserFilterAcceptsOnlySupportedRoles(string role, bool expectedValidity)
    {
        var query = new UserQuery { Role = role };

        var isValid = Validator.TryValidateObject(query, new ValidationContext(query), null, validateAllProperties: true);

        Assert.AreEqual(expectedValidity, isValid);
    }
}

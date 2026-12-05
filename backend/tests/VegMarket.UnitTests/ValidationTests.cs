using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

namespace VegMarket.UnitTests;

public sealed class ValidationTests
{
    [Theory]
    [InlineData("CENTRAL-01", "மையக் கிளை", true)]
    [InlineData("CENTRAL/01", "Central", false)]
    [InlineData("CENTRAL", "  ", false)]
    [InlineData("CENTRAL\n", "Central", false)]
    public void BranchValidationSupportsTamilAndRejectsInvalidIdentifiers(string code, string name, bool valid) =>
        Assert.Equal(valid, new CreateBranchValidator().Validate(new CreateBranch(code, name, null)).IsValid);

    [Fact]
    public void UserValidationRejectsOwnerCreationAndDuplicateGrants()
    {
        var branchId = Guid.NewGuid();
        var record = new CreateUser("staff.one", "Staff One", "test-only-passphrase", AccountRole.Staff,
            [new(branchId, false)]);
        var validator = new CreateUserValidator();
        Assert.True(validator.Validate(record).IsValid);
        Assert.False(validator.Validate(record with { Role = AccountRole.Owner }).IsValid);
        Assert.False(validator.Validate(record with { Branches = [new(branchId, false), new(branchId, true)] }).IsValid);
    }

    [Fact]
    public void ProductValidationRejectsUnknownSellingUnits()
    {
        var item = new CreateProduct(Guid.NewGuid(), "CARROT-1", "கேரட்", SellingUnit.Kilogram);
        var validator = new CreateProductValidator();
        Assert.True(validator.Validate(item).IsValid);
        Assert.False(validator.Validate(item with { Unit = (SellingUnit)99 }).IsValid);
    }
}

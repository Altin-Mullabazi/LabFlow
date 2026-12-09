using LabFlow.Application.Shared.Auth;
using Xunit;

namespace LabFlow.Tests.Application.Shared.Auth;

public class RolesAndPermissionsTests
{
    [Fact]
    public void Roles_have_the_expected_values()
    {
        Assert.Equal("Administrator", Roles.Administrator);
        Assert.Equal("LabEmployee", Roles.LabEmployee);
        Assert.Equal("Technician", Roles.Technician);
    }

    [Fact]
    public void CanReopenAnalysis_permission_has_the_expected_value()
    {
        Assert.Equal("CanReopenAnalysis", Permissions.CanReopenAnalysis);
    }
}

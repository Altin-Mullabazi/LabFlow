using LabFlow.Api.Security;
using LabFlow.Application.Shared.Auth;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LabFlow.Tests.Api.Security;

public class CurrentUserTests
{
    [Fact]
    public void Without_a_request_there_is_no_employee_and_no_permission()
    {
        var user = new CurrentUser(new HttpContextAccessor());

        Assert.Null(user.EmployeeId);
        Assert.Null(user.PatientId);
        Assert.Null(user.Role);
        Assert.False(user.HasPermission(Permissions.CanReopenAnalysis));
        Assert.Throws<InvalidOperationException>(() => user.Kind);
    }

    [Fact]
    public void A_staff_principal_exposes_the_loaded_state()
    {
        var state = new StaffAccountState(5, true, Roles.LabEmployee, new HashSet<string> { Permissions.CanReopenAnalysis });
        var context = new DefaultHttpContext { User = StaffAccountLoader.CreatePrincipal(state, StaffSecurity.Scheme) };
        var user = new CurrentUser(new HttpContextAccessor { HttpContext = context });

        Assert.Equal(UserKind.Staff, user.Kind);
        Assert.Equal(5, user.EmployeeId);
        Assert.Equal(Roles.LabEmployee, user.Role);
        Assert.True(user.HasPermission(Permissions.CanReopenAnalysis));
        Assert.False(user.HasPermission("Other"));
    }

    [Fact]
    public void A_policy_exists_for_every_role_and_permission()
    {
        Assert.Equal([Roles.Administrator, Roles.LabEmployee, Roles.Technician], StaffPolicies.ConstantsOf(typeof(Roles)));
        Assert.Equal([Permissions.CanReopenAnalysis], StaffPolicies.ConstantsOf(typeof(Permissions)));
    }
}

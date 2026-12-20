using System.Security.Claims;
using LabFlow.Api.Security;
using LabFlow.Application.PatientPortal.Auth;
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

    private static CurrentUser For(params Claim[] claims) =>
        new(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, PatientSecurity.Scheme)) }
        });

    [Fact]
    public void A_patient_principal_is_a_patient_with_only_an_id()
    {
        var user = For(new Claim("sub", "42"), new Claim(PatientTokenDefaults.KindClaim, PatientTokenDefaults.Kind));

        Assert.Equal(UserKind.Patient, user.Kind);
        Assert.Equal(42, user.PatientId);
        Assert.Null(user.EmployeeId);
        Assert.Null(user.Role);
        Assert.False(user.HasPermission(Permissions.CanReopenAnalysis));
    }

    [Fact]
    public void A_staff_principal_has_no_patient_id()
    {
        var state = new StaffAccountState(5, true, Roles.LabEmployee, new HashSet<string>());
        var context = new DefaultHttpContext { User = StaffAccountLoader.CreatePrincipal(state, StaffSecurity.Scheme) };

        Assert.Null(new CurrentUser(new HttpContextAccessor { HttpContext = context }).PatientId);
    }

    [Fact]
    public void A_principal_without_a_known_kind_is_no_user()
    {
        var user = For(new Claim("sub", "42"), new Claim(PatientTokenDefaults.KindClaim, "Other"));

        Assert.Throws<InvalidOperationException>(() => user.Kind);
        Assert.Null(user.PatientId);
    }
}

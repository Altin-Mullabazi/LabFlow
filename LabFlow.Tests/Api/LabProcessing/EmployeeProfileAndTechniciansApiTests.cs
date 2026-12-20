using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LabFlow.Api.Controllers.LabProcessing;
using LabFlow.Application.LabProcessing.Dtos;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Tests.Integration.Concurrency;
using Xunit;
using static LabFlow.Tests.Api.LabProcessing.LabFlowApiHost;

namespace LabFlow.Tests.Api.LabProcessing;

/// <summary>
/// GET api/employees/me and GET api/employees/technicians over HTTP, with the real composition root on PostgreSQL,
/// real staff accounts and tokens from the login endpoint (<see cref="LabFlowApiHost"/>).
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class EmployeeProfileAndTechniciansApiTests : IAsyncLifetime
{
    private readonly PostgreSqlFixture _db;
    private LabFlowApiHost _api = null!;

    public EmployeeProfileAndTechniciansApiTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    public async Task InitializeAsync() => _api = await LabFlowApiHost.Start(_db);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    // GET api/employees/me

    [Theory]
    [InlineData(EmployeeRole.LabEmployee)]
    [InlineData(EmployeeRole.Technician)]
    [InlineData(EmployeeRole.Administrator)]
    public async Task Me_returns_the_profile_of_the_caller_for_every_role(EmployeeRole role)
    {
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var staff = await _api.NewStaff(role);
        // NewStaff gives the account its own login email; the profile shows the email of the employee row.
        var employee = await _api.Get<EmployeeDetail>($"/api/employees/{staff.EmployeeId}", admin.Token);

        // "me" is not taken for {id:int}: the answer is the profile, not 404 or 400.
        var response = await _api.Send("GET", "/api/employees/me", staff.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = (await response.Content.ReadFromJsonAsync<MyProfile>())!;
        Assert.Equal((staff.EmployeeId, "Test Employee", employee.Email, role.ToString(), (string?)null),
            (profile.EmployeeId, profile.FullName, profile.Email, profile.Role, profile.Specialization));
        Assert.Empty(profile.Permissions);
    }

    [Fact]
    public async Task Me_shows_a_permission_and_a_role_change_with_the_same_token()
    {
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var staff = await _api.NewStaff(EmployeeRole.LabEmployee);

        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/employees/{staff.EmployeeId}/permissions",
            admin.Token, new SetPermissionBody(Permissions.CanReopenAnalysis, true))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _api.Send("POST", $"/api/employees/{staff.EmployeeId}/role",
            admin.Token, new ChangeRoleBody(EmployeeRole.Technician))).StatusCode);

        var profile = await _api.Get<MyProfile>("/api/employees/me", staff.Token);

        Assert.Equal("Technician", profile.Role);
        Assert.Equal([Permissions.CanReopenAnalysis], profile.Permissions);
    }

    [Fact]
    public async Task Me_without_a_token_is_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Send("GET", "/api/employees/me", null)).StatusCode);
    }

    // GET api/employees/technicians

    [Theory]
    [InlineData(EmployeeRole.LabEmployee)]
    [InlineData(EmployeeRole.Administrator)]
    public async Task Technicians_lists_active_technicians_by_name_without_email_or_personal_number(EmployeeRole role)
    {
        var admin = await _api.NewStaff(EmployeeRole.Administrator);
        var caller = await _api.NewStaff(role);
        var active = await _api.NewStaff(EmployeeRole.Technician);
        var inactive = await _api.NewStaff(EmployeeRole.Technician);
        var labEmployee = await _api.NewStaff(EmployeeRole.LabEmployee);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _api.Send("POST", $"/api/employees/{inactive.EmployeeId}/deactivate", admin.Token)).StatusCode);

        var response = await _api.Send("GET", "/api/employees/technicians", caller.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.All(json.RootElement.EnumerateArray(), item => Assert.Equal(
            ["employeeId", "fullName", "specialization"],
            item.EnumerateObject().Select(p => p.Name)));

        var technicians = json.RootElement.Deserialize<List<TechnicianItem>>(JsonSerializerOptions.Web)!;
        var ids = technicians.Select(t => t.EmployeeId).ToList();
        Assert.Contains(active.EmployeeId, ids);
        Assert.DoesNotContain(inactive.EmployeeId, ids);
        Assert.DoesNotContain(labEmployee.EmployeeId, ids);
        Assert.DoesNotContain(admin.EmployeeId, ids);
        Assert.DoesNotContain(caller.EmployeeId, ids);
        Assert.Equal(technicians.Select(t => t.FullName).Order(StringComparer.InvariantCultureIgnoreCase),
            technicians.Select(t => t.FullName));
        Assert.Contains(new TechnicianItem(active.EmployeeId, "Test Employee", null), technicians);
    }

    [Fact]
    public async Task Technicians_is_403_for_a_technician_and_401_without_a_token()
    {
        var technician = await _api.NewStaff(EmployeeRole.Technician);

        var forbidden = await _api.Send("GET", "/api/employees/technicians", technician.Token);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(403, (await Problem(forbidden)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _api.Send("GET", "/api/employees/technicians", null)).StatusCode);
    }
}

using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.LabProcessing;

public class EmployeeTests
{
    private static Employee NewEmployee() =>
        Employee.Create("1234567890", "Arta Krasniqi", "arta@labflow.test", EmployeeRole.Technician, "Hematology");

    [Fact]
    public void Create_sets_the_fields_and_starts_at_version_zero()
    {
        var e = Employee.Create(" 1234567890 ", " Arta Krasniqi ", " Arta@LabFlow.Test ", EmployeeRole.LabEmployee);

        Assert.Equal("1234567890", e.PersonalNumber);
        Assert.Equal("Arta Krasniqi", e.FullName);
        Assert.Equal("arta@labflow.test", e.Email);
        Assert.Equal(EmployeeRole.LabEmployee, e.Role);
        Assert.Null(e.Specialization);
        Assert.Equal(0, e.Version);
    }

    [Theory]
    [InlineData("", "Arta", "arta@labflow.test")]
    [InlineData("123", "  ", "arta@labflow.test")]
    [InlineData("123", "Arta", "")]
    public void Create_rejects_missing_required_fields(string personalNumber, string fullName, string email)
    {
        Assert.Throws<DomainException>(() => Employee.Create(personalNumber, fullName, email, EmployeeRole.Technician));
    }

    [Theory]
    [InlineData("arta")]
    [InlineData("arta@")]
    [InlineData("@labflow.test")]
    [InlineData("arta@localhost")]
    [InlineData("Arta <arta@labflow.test>")]
    [InlineData("arta @labflow.test")]
    public void Create_rejects_an_invalid_email(string email)
    {
        Assert.Throws<DomainException>(() => Employee.Create("123", "Arta", email, EmployeeRole.Technician));
    }

    [Fact]
    public void Create_rejects_an_unknown_role()
    {
        Assert.Throws<DomainException>(() => Employee.Create("123", "Arta", "arta@labflow.test", (EmployeeRole)99));
    }

    [Fact]
    public void Create_rejects_a_value_longer_than_its_column()
    {
        var tooLong = new string('a', Employee.FullNameMaxLength + 1);
        Assert.Throws<DomainException>(() => Employee.Create("123", tooLong, "arta@labflow.test", EmployeeRole.Technician));
    }

    [Fact]
    public void UpdateProfile_changes_name_email_and_specialization()
    {
        var e = NewEmployee();

        e.UpdateProfile("Arta Berisha", "ARTA.B@labflow.test", "  ");

        Assert.Equal("Arta Berisha", e.FullName);
        Assert.Equal("arta.b@labflow.test", e.Email);
        Assert.Null(e.Specialization);
        Assert.Equal("1234567890", e.PersonalNumber);
        Assert.Equal(EmployeeRole.Technician, e.Role);
    }

    [Fact]
    public void UpdateProfile_with_an_invalid_value_changes_nothing()
    {
        var e = NewEmployee();

        Assert.Throws<DomainException>(() => e.UpdateProfile("New Name", "not-an-email", "Biochemistry"));

        Assert.Equal("Arta Krasniqi", e.FullName);
        Assert.Equal("arta@labflow.test", e.Email);
        Assert.Equal("Hematology", e.Specialization);
    }

    [Fact]
    public void ChangeRole_sets_a_known_role_and_rejects_an_unknown_one()
    {
        var e = NewEmployee();

        e.ChangeRole(EmployeeRole.Administrator);
        Assert.Equal(EmployeeRole.Administrator, e.Role);

        Assert.Throws<DomainException>(() => e.ChangeRole((EmployeeRole)42));
        Assert.Equal(EmployeeRole.Administrator, e.Role);
    }

    [Fact]
    public void Role_names_match_the_authorization_role_constants()
    {
        Assert.Equal(
            [Roles.Administrator, Roles.LabEmployee, Roles.Technician],
            Enum.GetNames<EmployeeRole>());
    }
}

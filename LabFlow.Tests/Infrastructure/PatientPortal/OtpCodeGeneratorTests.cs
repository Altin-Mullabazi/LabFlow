using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;
using Xunit;

namespace LabFlow.Tests.Infrastructure.PatientPortal;

public class OtpCodeGeneratorTests
{
    private readonly IOtpCodeGenerator _generator = OtpServices.Get<IOtpCodeGenerator>();

    [Fact]
    public void Codes_are_always_6_digits_and_not_all_equal()
    {
        var codes = Enumerable.Range(0, 1000).Select(_ => _generator.Generate()).ToList();

        Assert.All(codes, c => Assert.Matches("^[0-9]{6}$", c));
        Assert.True(codes.Distinct().Count() > 900);
    }

    [Fact]
    public void Leading_zeros_are_possible()
    {
        // Each code starts with 0 with probability 1/10: 1000 codes without one would be a broken generator.
        Assert.Contains(Enumerable.Range(0, 1000).Select(_ => _generator.Generate()), c => c[0] == '0');
    }

    [Fact]
    public void Every_digit_appears_in_every_position()
    {
        var codes = Enumerable.Range(0, 2000).Select(_ => _generator.Generate()).ToList();

        for (var position = 0; position < 6; position++)
        {
            Assert.Equal(10, codes.Select(c => c[position]).Distinct().Count());
        }
    }

    [Fact]
    public void The_length_comes_from_the_options()
    {
        var generator = OtpServices.Get<IOtpCodeGenerator>(new OtpOptions { CodeLength = 8 });

        Assert.Matches("^[0-9]{8}$", generator.Generate());
    }
}

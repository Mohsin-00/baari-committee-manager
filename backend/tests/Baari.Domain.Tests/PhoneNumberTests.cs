using Baari.Domain;

namespace Baari.Domain.Tests;

public class PhoneNumberTests
{
    [Theory]
    [InlineData("0300 1234567")]
    [InlineData("0300-1234567")]
    [InlineData("3001234567")]
    [InlineData("+92 300 1234567")]
    [InlineData("923001234567")]
    [InlineData("0092 300 1234567")]
    [InlineData("۰۳۰۰ ۱۲۳۴۵۶۷")]
    [InlineData("٠٣٠٠-١٢٣٤٥٦٧")]
    [InlineData("\u202A+92 300 1234567\u202C")] // Copied from WhatsApp, with unseen marks around it.
    public void Every_way_of_writing_a_number_gives_the_same_one(string input) =>
        Assert.Equal("+923001234567", PhoneNumber.Normalize(input));

    [Theory]
    [InlineData("+971 50 123 4567", "+971501234567")]
    [InlineData("0044 7700 900123", "+447700900123")]
    [InlineData("\u202A+44 7700 900123\u202C", "+447700900123")]
    public void Relatives_abroad_can_join(string input, string expected) =>
        Assert.Equal(expected, PhoneNumber.Normalize(input));

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("0300 123456")]
    [InlineData("0300 12345678")]
    [InlineData("+92 21 34567890")]
    [InlineData("not a number")]
    public void Typos_are_refused(string input) =>
        Assert.Equal("phone.invalid", Make.CodeOf(() => PhoneNumber.Normalize(input)));
}

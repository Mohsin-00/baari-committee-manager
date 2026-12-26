using System.Net;
using System.Text;

namespace Baari.Api.Tests;

public class UploadTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task A_program_named_like_a_picture_is_refused()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        var installment = await people[1].InstallmentAsync(id, 1);
        foreach (var bytes in new[] { "MZ this is a program"u8.ToArray(), Encoding.UTF8.GetBytes("<svg onload=alert(1)>"), [0xFF] })
            Assert.Equal("file.type", await Person.CodeAsync(HttpStatusCode.UnprocessableEntity,
                await people[1].SendProofAsync(id, installment.Id, app.Today, bytes, fileName: "receipt.png")));
        Assert.Equal("payment.proof_required", await Person.CodeAsync(HttpStatusCode.UnprocessableEntity,
            await people[1].SendProofAsync(id, installment.Id, app.Today, file: [])));
    }

    [Fact]
    public async Task A_file_over_8_mb_is_refused()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        var installment = await people[1].InstallmentAsync(id, 1);
        var large = new byte[8 * 1024 * 1024 + 1];
        Person.Png.CopyTo(large, 0);
        Assert.Equal("file.too_large", await Person.CodeAsync(HttpStatusCode.UnprocessableEntity, await people[1].SendProofAsync(id, installment.Id, app.Today, large)));
    }

    [Fact]
    public async Task A_screenshot_or_transaction_number_used_before_is_pointed_out()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal", "Fatima"]);
        byte[] screenshot = [.. Person.Png, 42];
        async Task Send(Person person, int round, byte[]? file, string reference)
        {
            var response = await person.SendProofAsync(id, (await person.InstallmentAsync(id, round)).Id, app.Today, file, reference);
            Assert.True(response.IsSuccessStatusCode);
        }

        await Send(people[1], 1, screenshot, "TID-100");
        await Send(people[1], 2, screenshot, "TID-200");
        await Send(people[2], 1, null, "tid-100");

        var view = await people[0].CommitteeAsync(id);
        var bilal = view.Members.Single(m => m.Name == "Bilal").Id;
        var second = view.Reviews.Single(r => r.MemberId == bilal && r.Round == 2);
        Assert.Contains(second.Repeats, r => r.SameFile && r.Round == 1 && r.MemberId == bilal);
        var fatimas = view.Reviews.Single(r => r.MemberId != bilal);
        Assert.Contains(fatimas.Repeats, r => !r.SameFile && r.MemberId == bilal);
    }
}

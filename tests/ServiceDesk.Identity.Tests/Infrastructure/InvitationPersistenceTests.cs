using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Tests.Infrastructure;

/// <summary>
/// DATABASE §2: the raw invitation token is never stored. Saving an invitation is captured at the point EF Core
/// hands the command to SQL Server, so the assertions see exactly what would reach the database.
/// </summary>
public sealed class InvitationPersistenceTests
{
    private static readonly UserId _admin = new(Guid.Parse("0a6c1b1e-0000-0000-0000-000000000001"));

    public static TheoryData<string> Kinds => ["Staff", "Requester"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task B011_only_the_token_hash_reaches_the_database(string kind)
    {
        var capture = new CapturingInterceptor(typeof(int));
        await using var db = TestContexts.Create(capture);
        var issued = kind == "Staff"
            ? Invitation.IssueStaff("agent@example.test", [StaffRole.Agent], _admin, new FixedTimeProvider())
            : Invitation.IssueRequester("requester@example.test", organizationId: 3, _admin, new FixedTimeProvider());
        var rawBytes = Base64Url.DecodeFromChars(issued.RevealToken());

        db.Invitations.Add(issued.Invitation);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var insert = Assert.Single(capture.Commands);
        Assert.Contains("INSERT INTO [identity].[Invitations]", insert.Sql, StringComparison.Ordinal);
        Assert.Contains(insert.Values, v => v is byte[] b && b.SequenceEqual(SHA256.HashData(rawBytes)));
        AssertNowhere(insert, issued.RevealToken(), rawBytes);
        Assert.Equal(1, issued.Invitation.Id);
    }

    private static void AssertNowhere(CapturedCommand command, string token, byte[] rawBytes)
    {
        string[] forms = [token, Convert.ToBase64String(rawBytes), Convert.ToHexString(rawBytes), Convert.ToHexStringLower(rawBytes)];
        Assert.All(forms, form => Assert.DoesNotContain(form, command.Sql, StringComparison.OrdinalIgnoreCase));
        Assert.All(command.Values, value =>
        {
            switch (value)
            {
                case string text:
                    Assert.All(forms, form => Assert.DoesNotContain(form, text, StringComparison.OrdinalIgnoreCase));
                    break;
                case byte[] bytes:
                    Assert.False(bytes.AsSpan().IndexOf(rawBytes) >= 0, "The raw token bytes were sent to the database.");
                    Assert.False(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(token)) >= 0, "The encoded token was sent to the database.");
                    break;
                default:
                    break;
            }
        });
    }
}

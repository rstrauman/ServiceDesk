using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Tests.Infrastructure;

/// <summary>SECURITY §3, DATABASE §2: what the audit writer stores for each event.</summary>
public sealed class AuthAuditWriterTests
{
    private static readonly UserId _admin = new(Guid.Parse("0a6c1b1e-0000-0000-0000-00000000000a"));
    private static readonly UserId _user = new(Guid.Parse("0a6c1b1e-0000-0000-0000-00000000000b"));
    private static readonly IPAddress _ip = IPAddress.Parse("198.51.100.20");
    private static readonly byte[] _keyBytes = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    private static readonly AuditEmailHashKey _key = new(_keyBytes);

    public static TheoryData<string, Guid?, Guid?> Events => new()
    {
        { "LoginSucceeded", _user.Value, _user.Value },
        { "LoginFailed", null, _user.Value },
        { "LockedOut", null, _user.Value },
        { "Logout", _user.Value, _user.Value },
        { "PasswordResetRequested", null, _user.Value },
        { "PasswordResetCompleted", _user.Value, _user.Value },
        { "UserDeactivated", _admin.Value, _user.Value },
        { "UserReactivated", _admin.Value, _user.Value },
    };

    [Theory]
    [MemberData(nameof(Events))]
    public void Events_without_details_record_type_actor_target_time_and_address(string method, Guid? actor, Guid? target)
    {
        var (db, writer) = Create();
        using (db)
        {
            var entry = method switch
            {
                "LoginSucceeded" => writer.LoginSucceeded(_user, _ip),
                "LoginFailed" => writer.LoginFailed(_user, _ip),
                "LockedOut" => writer.LockedOut(_user, _ip),
                "Logout" => writer.Logout(_user, _ip),
                "PasswordResetRequested" => writer.PasswordResetRequested(_user, _ip),
                "PasswordResetCompleted" => writer.PasswordResetCompleted(_user, _ip),
                "UserDeactivated" => writer.UserDeactivated(_admin, _user, _ip),
                "UserReactivated" => writer.UserReactivated(_admin, _user, _ip),
                _ => throw new ArgumentOutOfRangeException(nameof(method)),
            };

            Assert.Equal(method, entry.EventType.ToString()); // Each method records the event of the same name.
            Assert.Equal(actor, entry.ActorUserId);
            Assert.Equal(target, entry.TargetUserId);
            Assert.Equal(FixedTimeProvider.Now.UtcDateTime, entry.OccurredAt);
            Assert.Equal("198.51.100.20", entry.IpAddress);
            Assert.Null(entry.Details);
            Assert.Same(entry, Assert.Single(db.ChangeTracker.Entries<AuthAuditEntry>()).Entity);
        }
    }

    [Fact]
    public void A_role_change_stores_the_old_and_new_roles_as_names()
    {
        var (db, writer) = Create();
        using (db)
        {
            var entry = writer.RoleChanged(_admin, _user, [StaffRole.TeamLead, StaffRole.Agent], [StaffRole.Agent, StaffRole.Admin, StaffRole.Agent], _ip);

            Assert.Equal(AuthAuditEventType.RoleChanged, entry.EventType);
            Assert.Equal((_admin.Value, _user.Value), (entry.ActorUserId!.Value, entry.TargetUserId!.Value));
            Assert.Equal("""{"oldRoles":["Agent","TeamLead"],"newRoles":["Agent","Admin"]}""", entry.Details);
        }
    }

    [Fact]
    public void Invitation_events_store_the_invitation_id()
    {
        var (db, writer) = Create();
        using (db)
        {
            var sent = writer.InvitationSent(_admin, 17, _ip);
            var accepted = writer.InvitationAccepted(_user, 17, null);

            Assert.Equal((AuthAuditEventType.InvitationSent, _admin.Value, (Guid?)null), (sent.EventType, sent.ActorUserId!.Value, sent.TargetUserId));
            Assert.Equal((AuthAuditEventType.InvitationAccepted, _user.Value, _user.Value), (accepted.EventType, accepted.ActorUserId!.Value, accepted.TargetUserId!.Value));
            Assert.Equal("""{"invitationId":17}""", sent.Details);
            Assert.Equal(sent.Details, accepted.Details);
            Assert.Null(accepted.IpAddress);
        }
    }

    // DATABASE §2: someone may type a password into the email field, so the attempted email is stored only hashed.
    [Fact]
    public async Task B011_a_failed_login_for_an_unknown_email_stores_no_target_and_only_the_email_hash()
    {
        const string typed = "Correct Horse Battery Staple";
        var capture = new CapturingInterceptor(typeof(long));
        await using var db = TestContexts.Create(capture);
        var writer = new AuthAuditWriter(db, new FixedTimeProvider(), _key);

        var entry = writer.LoginFailedForUnknownEmail(typed, _ip);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AuthAuditEventType.LoginFailed, entry.EventType);
        Assert.Null(entry.TargetUserId);
        Assert.Null(entry.ActorUserId);
        var hash = Convert.ToHexStringLower(HMACSHA256.HashData(_keyBytes, Encoding.UTF8.GetBytes(typed.ToUpperInvariant())));
        Assert.Equal($$"""{"emailHmac":"{{hash}}"}""", entry.Details);

        var insert = Assert.Single(capture.Commands);
        Assert.Contains("INSERT INTO [identity].[AuthAuditLog]", insert.Sql, StringComparison.Ordinal);
        Assert.Contains(insert.Values, v => v is string s && s.Contains(hash, StringComparison.Ordinal));
        Assert.DoesNotContain(insert.Values, v => v is string s && s.Contains("horse", StringComparison.OrdinalIgnoreCase));
    }

    // Details are typed: every shape the writer can store has only IDs, role names or a hash.
    [Fact]
    public void Details_types_hold_no_free_text()
    {
        var detailTypes = typeof(AuthAuditDetails).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(AuthAuditDetails))).ToList();

        Assert.Equal(["InvitationDetails", "RoleChangeDetails", "UnknownEmailDetails"], detailTypes.Select(t => t.Name).Order(StringComparer.Ordinal));
        var unknownEmail = typeof(UnknownEmailDetails);
        Assert.All(unknownEmail.GetConstructors(), c => Assert.False(c.IsPublic || c.IsAssembly, "Only UnknownEmailDetails.For (which hashes with the key) may create it."));
        Assert.DoesNotContain(
            typeof(IAuthAuditWriter).GetMethods().SelectMany(m => m.GetParameters()),
            p => p.ParameterType == typeof(string) && p.Name != "attemptedEmail");
        Assert.Contains("emailHmac", JsonSerializer.Serialize(UnknownEmailDetails.For("x@example.test", _key), JsonSerializerOptions.Web), StringComparison.Ordinal);
    }

    private static (IdentityDbContext Db, AuthAuditWriter Writer) Create()
    {
        var db = TestContexts.Create();
        return (db, new AuthAuditWriter(db, new FixedTimeProvider(), _key));
    }
}

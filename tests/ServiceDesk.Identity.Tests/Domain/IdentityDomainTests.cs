using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ServiceDesk.Identity.Contracts;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Tests.Domain;

public sealed class UserTests
{
    private readonly FixedTimeProvider _time = new();

    [Fact]
    public void CreateStaff_is_an_active_staff_user_with_no_organization_created_now()
    {
        var user = User.CreateStaff("  admin@example.test ", " Ada Admin ", _time);

        Assert.Equal(UserKind.Staff, user.Kind);
        Assert.Null(user.OrganizationId);
        Assert.Equal("admin@example.test", user.Email);
        Assert.Equal("admin@example.test", user.UserName);
        Assert.Equal("Ada Admin", user.DisplayName);
        Assert.True(user.IsActive);
        Assert.Equal(FixedTimeProvider.Now.UtcDateTime, user.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, user.CreatedAt.Kind);
        Assert.Null(user.DeactivatedAt);
        Assert.Null(user.LastLoginAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(42)]
    public void CreateRequester_keeps_the_organization(int? organizationId)
    {
        var user = User.CreateRequester("req@example.test", "Rita Requester", organizationId, _time);

        Assert.Equal(UserKind.Requester, user.Kind);
        Assert.Equal(organizationId, user.OrganizationId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void A_display_name_is_required(string? displayName) =>
        Assert.Throws<ArgumentException>(() => User.CreateStaff("a@example.test", displayName!, _time));

    [Fact]
    public void A_display_name_is_at_most_100_characters()
    {
        Assert.Equal(100, User.CreateStaff("a@example.test", new string('d', 100), _time).DisplayName.Length);
        Assert.Throws<ArgumentException>(() => User.CreateStaff("a@example.test", new string('d', 101), _time));
    }

    [Fact]
    public void An_email_is_required_and_at_most_256_characters()
    {
        Assert.Throws<ArgumentException>(() => User.CreateStaff(" ", "Name", _time));
        Assert.Throws<ArgumentException>(() => User.CreateStaff(new string('e', 245) + "@example.test", "Name", _time));
    }
}

public sealed class InvitationTokenTests
{
    [Fact]
    public void Generate_returns_32_random_bytes_as_base64url_and_their_SHA256()
    {
        var (token, hash) = InvitationToken.Generate();

        Assert.Equal(43, token.Length);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        var bytes = Base64Url.DecodeFromChars(token);
        Assert.Equal(32, bytes.Length);
        Assert.Equal(SHA256.HashData(bytes), hash);
    }

    [Fact]
    public void Generate_never_repeats_a_token()
    {
        var tokens = Enumerable.Range(0, 1000).Select(_ => InvitationToken.Generate().Token).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(1000, tokens.Count);
    }

    [Fact]
    public void TryHash_finds_the_stored_hash_from_the_presented_token()
    {
        var (token, hash) = InvitationToken.Generate();

        Assert.True(InvitationToken.TryHash(token, out var found));
        Assert.Equal(hash, found);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 44 characters
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA*")] // not base64url
    public void TryHash_rejects_a_malformed_token(string? token) =>
        Assert.False(InvitationToken.TryHash(token, out _));
}

public sealed class InvitationTests
{
    private static readonly UserId _admin = new(Guid.Parse("0a6c1b1e-0000-0000-0000-000000000001"));
    private readonly FixedTimeProvider _time = new();

    [Fact]
    public void D017_an_invitation_expires_7_days_after_it_is_created()
    {
        var issued = Invitation.IssueRequester("req@example.test", organizationId: 7, _admin, _time);

        Assert.Equal(FixedTimeProvider.Now.UtcDateTime, issued.Invitation.CreatedAt);
        Assert.Equal(FixedTimeProvider.Now.UtcDateTime.AddDays(7), issued.Invitation.ExpiresAt);
        Assert.Null(issued.Invitation.AcceptedAt);
        Assert.Null(issued.Invitation.RevokedAt);
        Assert.Equal(_admin.Value, issued.Invitation.CreatedById);
    }

    [Fact]
    public void The_raw_token_is_returned_once_and_the_invitation_holds_only_its_hash()
    {
        var issued = Invitation.IssueStaff("agent@example.test", [StaffRole.Agent], _admin, _time);
        var raw = Base64Url.DecodeFromChars(issued.Token);

        Assert.Equal(SHA256.HashData(raw), issued.Invitation.TokenHash);
        Assert.NotEqual(raw, issued.Invitation.TokenHash);
        Assert.DoesNotContain(issued.Token, issued.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(
            typeof(Invitation).GetProperties(),
            p => p.PropertyType == typeof(string) && issued.Token.Equals(p.GetValue(issued.Invitation)));
    }

    [Fact]
    public void A_staff_invitation_holds_its_sorted_distinct_roles_and_no_organization()
    {
        var issued = Invitation.IssueStaff("lead@example.test", [StaffRole.TeamLead, StaffRole.Agent, StaffRole.Agent], _admin, _time);

        Assert.Equal(UserKind.Staff, issued.Invitation.Kind);
        Assert.Equal("Agent,TeamLead", issued.Invitation.Roles);
        Assert.Equal([StaffRole.Agent, StaffRole.TeamLead], issued.Invitation.StaffRoles);
        Assert.Null(issued.Invitation.OrganizationId);
    }

    [Fact]
    public void A_staff_invitation_needs_a_known_role()
    {
        Assert.Throws<ArgumentException>(() => Invitation.IssueStaff("x@example.test", [], _admin, _time));
        Assert.Throws<ArgumentException>(() => Invitation.IssueStaff("x@example.test", [(StaffRole)99], _admin, _time));
    }

    [Fact]
    public void A_requester_invitation_has_no_roles()
    {
        var issued = Invitation.IssueRequester("req@example.test", organizationId: null, _admin, _time);

        Assert.Equal(UserKind.Requester, issued.Invitation.Kind);
        Assert.Null(issued.Invitation.Roles);
        Assert.Empty(issued.Invitation.StaffRoles);
    }
}

public sealed class AuthAuditEntryTests
{
    private readonly FixedTimeProvider _time = new();

    [Fact]
    public void An_entry_records_event_actor_target_time_and_address()
    {
        var actor = new UserId(Guid.NewGuid());
        var target = new UserId(Guid.NewGuid());

        var entry = AuthAuditEntry.Create(AuthAuditEventType.UserDeactivated, actor, target, IPAddress.Parse("203.0.113.9"), details: null, _time);

        Assert.Equal(AuthAuditEventType.UserDeactivated, entry.EventType);
        Assert.Equal(actor.Value, entry.ActorUserId);
        Assert.Equal(target.Value, entry.TargetUserId);
        Assert.Equal(FixedTimeProvider.Now.UtcDateTime, entry.OccurredAt);
        Assert.Equal("203.0.113.9", entry.IpAddress);
        Assert.Null(entry.Details);
    }

    [Theory]
    [InlineData("::ffff:198.51.100.7", "198.51.100.7")]
    [InlineData("2001:db8::1", "2001:db8::1")]
    [InlineData("fe80::1%12345", "fe80::1")]
    [InlineData("ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff")]
    public void Addresses_are_stored_without_zone_and_as_IPv4_when_mapped(string address, string stored)
    {
        var formatted = AuthAuditEntry.Format(IPAddress.Parse(address));

        Assert.Equal(stored, formatted);
        Assert.True(formatted!.Length <= AuthAuditEntry.IpAddressMaxLength);
    }

    [Fact]
    public void An_unknown_email_is_kept_only_as_the_SHA256_of_its_normalized_form()
    {
        var details = UnknownEmailDetails.For("  Someone@Example.TEST ");
        var json = JsonSerializer.Serialize(details);

        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("SOMEONE@EXAMPLE.TEST")));
        Assert.Equal(expected, details.EmailSha256);
        Assert.Equal(details, UnknownEmailDetails.For("someone@example.test"));
        Assert.DoesNotContain("example", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void An_unknown_event_type_is_rejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AuthAuditEntry.Create((AuthAuditEventType)99, null, null, null, null, _time));
}

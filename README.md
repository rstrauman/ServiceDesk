# ServiceDesk

A ticketing and service management platform for internal IT support and external customer support. Specs live in `docs/`.

## Local email (Mailpit)

In Development the app sends all email to [Mailpit](https://mailpit.axllent.org/) (MIT), a local mail catcher, so nothing reaches a real inbox (`appsettings.Development.json`: `localhost:1025`, `Security=None`).

1. Install Mailpit and run `mailpit` (SMTP on port 1025, web UI on http://localhost:8025).
2. Start the app. Queued emails appear in the web UI within seconds.

Outside Development, startup fails unless `Email:Smtp:Security` is `StartTls` or `SslOnConnect` (D-047) and `Email:Smtp:Host` and `Email:Smtp:From` are set (D-048). Put `Email:Smtp:Password` in user-secrets or an environment variable, never in `appsettings*.json`.

Tests never need Mailpit: they use a fake transport or an in-process fake SMTP server. To also run the one opt-in test against a running Mailpit, set `SERVICEDESK_TEST_MAILPIT=localhost:1025`.

## Local secrets

Secrets never go in `appsettings*.json`: the app refuses to start if it finds one there (D-047, D-049). In
Development, keep them in user-secrets (the Host has a `UserSecretsId`); elsewhere, use environment variables
(`Seeding__Admin__Password`, `Identity__AuditEmailHashKey`).

```sh
cd src/ServiceDesk.Host

# The first admin, created at startup when no user holds the Admin role (12–128 character password).
dotnet user-secrets set "Seeding:Admin:Email" "admin@example.com"
dotnet user-secrets set "Seeding:Admin:DisplayName" "Admin"
dotnet user-secrets set "Seeding:Admin:Password" "<12 to 128 characters>"

# Key for hashing unknown emails in the auth audit log: base64 of at least 32 random bytes.
# Optional in Development (a fixed, non-secret key is used); required everywhere else.
dotnet user-secrets set "Identity:AuditEmailHashKey" "$(openssl rand -base64 32)"
```

Email and display name are not secrets and may also live in configuration files; only the password and the key are
restricted.

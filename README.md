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

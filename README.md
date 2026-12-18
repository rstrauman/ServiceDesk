# ServiceDesk

A ticketing and service management platform for internal IT support and external customer support. Specs live in `docs/`.

## Local email (Mailpit)

In Development the app sends all email to [Mailpit](https://mailpit.axllent.org/) (MIT), a local mail catcher, so nothing reaches a real inbox (`appsettings.Development.json`: `localhost:1025`, `Security=None`).

1. Install Mailpit and run `mailpit` (SMTP on port 1025, web UI on http://localhost:8025).
2. Start the app. Queued emails appear in the web UI within seconds.

Outside Development, startup fails unless `Email:Smtp:Security` is `StartTls` or `SslOnConnect` (D-047) and `Email:Smtp:Host` and `Email:Smtp:From` are set (D-048). Put `Email:Smtp:Password` in user-secrets or an environment variable, never in `appsettings*.json`.

Tests never need Mailpit: they use a fake transport or an in-process fake SMTP server. To also run the one opt-in test against a running Mailpit, set `SERVICEDESK_TEST_MAILPIT=localhost:1025`.

# Agri-Energy Connect

Agri-Energy Connect is an individual academic ASP.NET Core MVC capstone prototype. It sketches how farmers and staff could manage product listings, a community forum and audit records in one local application.

It is a prototype with fictional data. It is not a hosted product, and it is not a claim of production security, compliance or accessibility conformance.

## What is in this checkout

- ASP.NET Core MVC on .NET 9, Entity Framework Core and SQLite
- ASP.NET Core Identity with Farmer, Employee and Admin roles
- Razor views, Bootstrap, and the `aec-` component styles in `wwwroot/css/aec.css`
- English (South Africa), Afrikaans and isiZulu resource files
- xUnit tests, including role and ownership checks

Public registration can create a farmer only. Employee and Admin accounts are created by the local seed, or invited by an administrator (`/Staff/Invite` or `POST /api/Auth/staff`). Product ownership is taken from the signed-in farmer. A posted farmer or user id cannot reassign a listing or a farmer profile.

## Run locally

Install the .NET 9 SDK, then from the repository root:

```
dotnet restore ./ST10038937_prog7311_poe1.sln
dotnet run --project ./ST10038937_prog7311_poe1/ST10038937_prog7311_poe1.csproj
```

Open the URL printed by ASP.NET Core. The port comes from the launch profile and can vary.

On first start the app creates `app.db` in the working directory and seeds fictional farmers, products and staff accounts. The database file is gitignored. To start again, stop the app and delete `app.db`.

### JWT signing key

The signing key is not stored in `appsettings.json`. A key that used to be committed there is burned: it remains in git history and must not be reused.

For local Development, if no key is configured, the app uses a development-only fallback and prints a warning. Do not use that fallback outside this prototype.

To set your own local key, use either user-secrets or an environment variable (at least 32 characters):

```
dotnet user-secrets set "JwtSettings:SecretKey" "replace-with-a-local-key-of-32-characters-or-more" --project ./ST10038937_prog7311_poe1/ST10038937_prog7311_poe1.csproj
```

```
export JWT_SECRET="replace-with-a-local-key-of-32-characters-or-more"
```

`JwtSettings__SecretKey` is also read from the environment. Outside Development the app refuses to start without a configured key.

### Fictional local accounts

These accounts exist only so the prototype can be clicked through. Do not reuse the passwords anywhere else.

| Role | Email | Password |
| --- | --- | --- |
| Admin | admin@agrienergy.com | Admin123! |
| Employee | employee@agrienergy.com | Employee1! |
| Farmer | john@farm.com | Farmer1! |
| Farmer | sarah@greenfarm.com | Farmer1! |
| Farmer | michael@organicfarm.com | Farmer1! |

The login page shows the same dummy credentials. Farmers created from the register page sign in as `username@farmer.com`.

## Tests

```
dotnet test ./ST10038937_prog7311_poe1.Tests/ST10038937_prog7311_poe1.Tests.csproj
```

A local run on 26 November 2026 passed **25/25** tests. That count is the tests in this checkout, not an older 18/18 claim. It does not prove deployment, load capacity or a security audit.

## Boundaries

- Academic capstone prototype with fictional records only
- SQLite on the local machine; no cloud database and no deployment is claimed
- Catalogue reads for products, farmers and forum posts are available without a login so the existing API checks can exercise them. Audit logs are limited to Employee and Admin
- Reliability, penetration testing and formal accessibility conformance have not been established
- The old JWT signing key is in git history and should be treated as compromised

## Layout

- `ST10038937_prog7311_poe1/Controllers` — MVC and API controllers
- `ST10038937_prog7311_poe1/Data` — DbContext, migrations and the local seed
- `ST10038937_prog7311_poe1/Models` — users, farmers, products, forum posts and audit logs
- `ST10038937_prog7311_poe1/Services` — identity, JWT, notifications and audit
- `ST10038937_prog7311_poe1/Views` — Razor views served by the app
- `ST10038937_prog7311_poe1/wwwroot/css/aec.css` — styles for the `aec-` classes used by those views

## Troubleshooting

- If startup says the database could not be seeded, delete `app.db` and start again. The seed passwords have to satisfy the Identity rules (at least 8 characters, with upper case, lower case, a digit and a symbol).
- If the port is in use, stop the previous process or use the address printed by the current run.
- If dependencies are missing, run `dotnet restore` from the repository root.

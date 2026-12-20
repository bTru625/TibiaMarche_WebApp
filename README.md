# TibiaMarché Web App

Web storefront and admin back office for **TibiaMarché**, a marketplace for one-of-a-kind [Tibia](https://www.tibia.com) items. Buyers browse, request and buy items in their own currency; admins list items, track deliveries and run maintenance. The same app also hosts the `/api/*` endpoints used by the companion Android app.

> **Status:** academic project, Stripe runs in **test mode only**. See [Project status](#project-status) for what is and is not tested.

## Table of contents

- [Features](#features)
- [Tech stack](#tech-stack)
- [Architecture](#architecture)
- [Getting started](#getting-started)
- [Configuration reference](#configuration-reference)
- [Running and testing](#running-and-testing)
- [Project structure](#project-structure)
- [Project status](#project-status)
- [Troubleshooting](#troubleshooting)
- [Contributing](#contributing)
- [Related repositories](#related-repositories)
- [License](#license)

## Features

**Buyers**
- Browse the catalogue and filter by vocation, level, price and server.
- Add items to a cart, check out, and pay by card (Stripe). Each order must be paid within 15 minutes.
- View prices and pay in CAD, USD, MXN, BRL or EUR.
- Request items that are out of stock and receive an email when a match is listed.
- Change password and email from the Account page.

**Admins**
- Add, edit, hold, release and delete items; set the gold-to-CAD rate used by the price calculator.
- See orders to deliver and mark them delivered.
- Review item requests, grouped by item and server.
- Start and stop maintenance mode.

**Platform**
- Exchange rates refresh automatically from the [Frankfurter API](https://frankfurter.dev).
- Character names are validated against the [TibiaData API](https://tibiadata.com) at checkout.
- Daily maintenance window: 3:55 to 4:55 AM Montreal time (`America/Toronto`), with a 5-minute warning banner.

## Tech stack

| Area | Technology |
|---|---|
| Framework | ASP.NET Core 9 MVC (Razor views), C# with nullable reference types |
| Auth | Firebase Authentication (REST) with a cookie for the web and Firebase ID tokens (JWT bearer) for `/api/*` |
| Database | Firebase Realtime Database through the REST API (the .NET Admin SDK has no Realtime Database support) |
| Payments | Stripe PaymentIntents and webhook (`Stripe.net`) |
| Email | SMTP through Gmail (`MailKit`) |
| Front end | Bootstrap, jQuery, vanilla JavaScript |

## Architecture

```
Browser ──────────┐
                  ├──▶ ASP.NET Core app ──▶ Firebase Auth + Realtime Database
Android app ──────┘    (MVC pages + /api)    Stripe, Frankfurter, TibiaData, Gmail SMTP
```

- The web app talks to the database with a **service account**, which bypasses database security rules. The rules protect the Android app and anyone calling the database directly.
- Background services: exchange-rate refresh (every 24 hours, every 2 minutes in Development), unpaid-order expiry (every minute) and the maintenance scheduler (every 10 seconds).
- Both clients share one database, so an item cannot be sold twice.

## Getting started

### Prerequisites

| Tool | Version | Notes |
|---|---|---|
| [.NET SDK](https://dotnet.microsoft.com/download) | 9.0 | Check with `dotnet --version` |
| [Git](https://git-scm.com) | any recent | |
| [Stripe CLI](https://docs.stripe.com/stripe-cli) | any recent | Needed to forward webhooks locally |
| IDE | Visual Studio 2022 17.12+ or VS Code with the C# Dev Kit | Optional |

You also need, from a project owner:
- Access to the Firebase project `tibimarche` (Realtime Database and Authentication).
- A **service account key** (JSON) for that project.
- Access to the team Stripe account in **test mode** (publishable key and secret key).
- Optional, for request emails: a Gmail address and a [Google app password](https://support.google.com/accounts/answer/185833).

### 1. Clone the repository

```bash
git clone https://github.com/bTru625/TibiaMarche_WebApp.git
cd TibiaMarche_WebApp
```

### 2. Restore and build

```bash
dotnet restore
dotnet build
```

### 3. Store the service account key outside the repo

Save the JSON key somewhere **outside** the project folder, for example `C:\keys\tibimarche-firebase-adminsdk.json` or `~/keys/tibimarche-firebase-adminsdk.json`. Files named `*firebase-adminsdk*.json` and `serviceAccount*.json` are git-ignored as a safety net, but they should never be inside the repo.

### 4. Set your secrets

Secrets are per person and are stored with [.NET user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets), never in git. Run these from the project folder:

```bash
dotnet user-secrets set "Firebase:ServiceAccountKeyPath" "/full/path/to/tibimarche-firebase-adminsdk.json"
dotnet user-secrets set "Stripe:PublishableKey" "pk_test_..."
dotnet user-secrets set "Stripe:SecretKey" "sk_test_..."
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..."   # see step 6

# Optional: request emails
dotnet user-secrets set "Email:Username" "project-account@gmail.com"
dotnet user-secrets set "Email:Password" "16-character app password"
```

Use **test** Stripe keys only (`pk_test_`, `sk_test_`).

### 5. Check the Firebase setup

- `Firebase:DatabaseUrl` and `Firebase:ProjectId` are already in `appsettings.json`.
- `Firebase:ApiKey` (the Firebase web API key, used for sign-in) is in `appsettings.Development.json`.
- The database security rules are published in the Firebase console. A **reference copy** is in [`firebase/database.rules.json`](firebase/database.rules.json). Editing that file does **not** change the live rules.

### 6. Start the Stripe webhook forwarder

Payments are confirmed by Stripe's webhook, so keep this running in a **second terminal** whenever you test payments:

```bash
stripe login
stripe listen --events payment_intent.succeeded --forward-to http://localhost:5065/api/stripe/webhook
```

The CLI prints a signing secret (`whsec_...`). Use it for `Stripe:WebhookSecret` in step 4. Each person has their own.

### 7. Run the app

```bash
dotnet run --launch-profile http
```

| Profile | URL |
|---|---|
| `http` | http://localhost:5065 |
| `https` | https://localhost:7280 (also serves http://localhost:5065) |

In Visual Studio, pick the `http` or `https` profile and press F5. HTTPS redirection is disabled in Development so the Android emulator can reach the app at `http://10.0.2.2:5065`.

### 8. Create an admin account

New sign-ups are always **buyers**. To make an admin:

1. Register normally in the app.
2. In the Firebase console, open Realtime Database and find `users/{uid}`.
3. Set `role` to `ADMIN` (uppercase).
4. Sign out and back in.

## Configuration reference

| Key | Where | Required | Purpose |
|---|---|---|---|
| `Firebase:DatabaseUrl` | `appsettings.json` | Yes | Realtime Database URL |
| `Firebase:ProjectId` | `appsettings.json` | Yes | Audience and issuer for Firebase ID tokens |
| `Firebase:ApiKey` | `appsettings.Development.json` | Yes | Web API key for Firebase Auth REST calls |
| `Firebase:ServiceAccountKeyPath` | user-secrets | Yes | Path to the service account JSON key |
| `Stripe:PublishableKey` | user-secrets | Yes | Sent to the browser and Android PaymentSheet |
| `Stripe:SecretKey` | user-secrets | Yes | Creates PaymentIntents |
| `Stripe:WebhookSecret` | user-secrets | Yes | Verifies webhook signatures |
| `Email:Username`, `Email:Password` | user-secrets | No | Gmail SMTP sign-in for request emails |
| `Email:Host`, `Email:Port`, `Email:FromName` | `appsettings.json` | No | SMTP settings |
| `ExchangeRates:*` | `appsettings*.json` | No | Frankfurter URL, refresh interval, retry delay |

Maintenance times are constants in `Services/SiteMaintenance/MaintenanceSchedule.cs`.

## Running and testing

**Test payments** use Stripe test mode. At checkout, pay with:

| Field | Value |
|---|---|
| Card number | `4242 4242 4242 4242` |
| Expiry | any future date |
| CVC / postal code | any values |

Stripe's minimum charge is 0.50 in most currencies and 10 in MXN. The order turns **Paid** only after the webhook arrives, so `stripe listen` must be running.

**Android emulator:** run the web app with the `http` profile and point the Android app at `http://10.0.2.2:5065`.

**Automated tests:** there is no automated test project yet. Features are checked by hand.

## Project structure

```
Controllers/        MVC controllers; Controllers/Api/ holds the JSON endpoints used by Android
Models/             Domain types (Item, Order, Cart, Server, Vocation, Status, ...)
Services/
  Auth/             Firebase sign-in, token verification, current user
  Data/             Repositories and business logic (items, cart, orders, requests)
  Email/            SMTP email and request notifications
  ExchangeRates/    Frankfurter client and background refresh
  Firebase/         Realtime Database REST client
  Payments/         Stripe PaymentIntents and webhook handling
  SiteMaintenance/  Daily and manual maintenance
  TibiaData/        Character-name validation
Views/              Razor views
wwwroot/            Static files, item and effect images, catalogue (data/items.json)
firebase/           Reference copy of the database security rules
docs/               Extra documentation
```

## Project status

Implemented: sign-in and registration, catalogue and filters, cart, checkout, orders and deliveries, exchange rates, and Stripe test payments on the web (a payment with the 4242 test card was confirmed end to end).

Written but **not yet fully tested**:
- **Maintenance mode** (daily window, manual start and stop, the 5-minute warning, order cancellation at start).
- Stripe edge cases: expired orders, duplicate webhooks, 3D Secure cards, and totals below Stripe's minimum.
- Android payments through the PaymentSheet.

Known limitations:
- Refunds and cancellations after payment are manual (done in the Stripe dashboard).
- The daily maintenance window only starts while the web app is running.
- The Tibia server list is a fixed list in `Services/Data/ServerList.cs`. The Android app keeps its own copy; update both when a world changes.

## Troubleshooting

| Symptom | Likely cause and fix |
|---|---|
| Startup error about the service account | `Firebase:ServiceAccountKeyPath` is missing or wrong. Check with `dotnet user-secrets list`. |
| Payment stays on "Pending" after paying | `stripe listen` is not running, or `Stripe:WebhookSecret` does not match the secret it printed. |
| Webhook returns 400 | Stale `whsec_` value. Run `stripe listen` again and update the secret. |
| Sign-in fails with an API key error | `Firebase:ApiKey` is missing (it lives in `appsettings.Development.json`). |
| Android emulator cannot connect | Use the `http` profile and the address `http://10.0.2.2:5065`, not `localhost`. |
| Site redirects every page to a maintenance page | A maintenance window is active. Sign in as an admin and stop it, or wait for the window to end. |
| No request emails arrive | `Email:Username` and `Email:Password` are not set, or the password is not a Google app password. |
| Permission denied from the database (Android) | Security rules. The web app is unaffected because it uses a service account. |

## Contributing

1. Create a branch from `main`: `git checkout -b feature/short-description`.
2. Keep secrets out of commits. Use user-secrets, and never commit key files.
3. Build before pushing: `dotnet build`.
4. Open a pull request into `main` and describe what changed and how it was tested.
5. If a change touches the data model, the server list or the security rules, update the Android app and the rules copy in `firebase/` too.

## Related repositories

- [TibiMarche](https://github.com/jorgehg9210/TibiMarche): the Android app, which uses the same Firebase project and calls this app's `/api/*` endpoints.

## License

License to be decided. Until a license is added, all rights are reserved.

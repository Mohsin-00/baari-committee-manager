# Baari (باری)

A shared record for savings committees (BC, kameti). Everyone in the committee sees who paid, who is late and whose turn is next.
Baari only keeps the record. It never holds or moves money: people keep paying each other the way they do now.

- **Create a committee**: amount, people, weekly, every two weeks or monthly, 2 to 50 shares. Set the order yourself, hold one live draw, or draw a name every round. A committee that is already running can be carried over.
- **Live draw**: everyone watches the names come out at the same moment, and every phone checks the result itself.
- **Payment proof**: members send a screenshot or photo, the organizer marks it as paid or sends it back with a reason. A screenshot that was used before gets a warning.
- **Reminders**: before the due date, on the day and when late, in the app and by email, plus a ready WhatsApp message.
- **A record nobody can quietly edit**, a read-only link for people outside the committee, turn swaps, a CSV download, and English and Urdu.
- People without a phone or account can be in a committee. The organizer writes down their payments.

## Start it with Docker

```powershell
docker compose up --build
```

The site is on http://localhost:8080. Emails land in a test inbox on http://localhost:8025. It starts with sample committees, and the first page has buttons to look around as the organizer or as a member.

For real use, copy `.env.example` to `.env` **before the first start** and set at least `BAARI_DEMO=false`, `DB_PASSWORD`, `BAARI_URL` and the `SMTP_` values. Put a proxy with HTTPS in front and set `BAARI_BEHIND_PROXY=true`.

`docker compose down -v` deletes everything, including the database.

## Start it without Docker

You need the .NET 10 SDK and Node.js (built with version 26). PostgreSQL comes with the setup.

```powershell
npm run setup
```

```powershell
npm run dev
```

Open http://localhost:5173. To be two people at once, open http://127.0.0.1:5173 as well: the browser keeps the two apart.

| Command | What it does |
| --- | --- |
| `npm test` | Every check: types, style, web tests, rules, and whole requests on a real PostgreSQL |
| `npm run reset` | Empties the local database. The next start fills it with sample data again |
| `npm run build` | Puts the finished site in `dist` |

To host it without Docker, run `npm run build`, then in `dist` set `ConnectionStrings__Db`, `App__Url` and `Storage__Path` and run `dotnet Baari.Api.dll`.

Back up two things: the database, and the storage folder (payment proofs and the sign-in key).

## How it is built

| Part | What is in it |
| --- | --- |
| `backend/src/Baari.Domain` | The rules of a committee, the draw and the record. No database or web code |
| `backend/src/Baari.Infrastructure` | PostgreSQL (EF Core), file storage, email |
| `backend/src/Baari.Api` | ASP.NET Core API, JWT sign-in, SignalR hub, reminders. Also serves the built web app |
| `frontend` | React with TypeScript |
| `shared/draw-vectors.json` | Examples that both the C# and the TypeScript draw must reproduce |

Every change locks the committee, applies the rule, adds a line to the record and commits it all together. Only then do people hear about it, so two people acting at once can't both win.

Sign-in uses a 15-minute access token kept in memory and a rotating refresh token in an HttpOnly cookie.

## Why the draw can be trusted

1. When the draw opens, the server picks a secret and puts its fingerprint (the seal) on the record.
2. Each member shakes the bowl, which mixes a random number from their own device into the result.
3. Once the draw starts nobody can add anything. The names follow from the secret and all the shakes.
4. At the end the secret is shown. Each phone checks the seal, checks that its own shake is in, and does the draw again.

**The limit:** someone who controls the server and also shakes last could try different shakes. Everyone shaking, with the organizer not going last, makes that harder.

## Why the record can be trusted

Each line contains the fingerprint of the line before it, so changing an old line breaks everything after it. The database refuses to edit or delete lines. Each device also remembers the newest line it saw and compares it on every visit.

**The limit:** someone who owns the database could rewrite the whole record. Only devices that visited before, or people who saved a fingerprint, would notice.

Phone numbers are not checked by SMS, so the organizer should look at who is asking to join.

## Compared with Oraan

Committee apps already exist, and Oraan is the best known in Pakistan. Baari does a different job. The Oraan column comes from its own pages, read in December 2026.

| | Oraan | Baari |
| --- | --- | --- |
| Who is in it | Oraan places you in its committees | Your own family, friends or office |
| Money | Goes through Oraan | Never touches it |
| Fee | Charged for early turns, none for the last ones | None |
| Length | 5 or 10 months | 2 to 50 rounds, weekly to monthly |
| Turns | Chosen at sign-up | Your order, or a live draw people can check |
| If someone doesn't pay | Oraan runs the committee and checks members | Your group handles it, with a clear record |

That last row is where Oraan is stronger: Baari shows who didn't pay, but it can't make them pay.

Sources: [App Store](https://apps.apple.com/pk/app/oraan/id1479970322), [Is Oraan real or fake](https://www.oraan.com/blog/oraan-committee-real-or-fake), [What is a committee](https://www.oraan.com/blog/what-is-a-committee-bc-kameti)

## Not included

Half shares, part payments, replacing a member midway, and withdrawing a request to join.

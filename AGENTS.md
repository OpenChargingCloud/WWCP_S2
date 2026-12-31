# Working on WWCP S2

An implementation of the S2 standard (S2 JSON v1.0.0 messages) and of S2 Connect 1.0.0 (discovery,
pairing, session initiation, unpairing) in C# on .NET 11, for resource managers (RM) and customer
energy managers (CEM). It builds on Styx (basic types) and Hermod (HTTP, WebSocket, DNS, TLS).

Use English for code, comments, documentation and commit messages.

## Find the right place

[CONVENTIONS.md](CONVENTIONS.md) is binding, and long: read sections 1 to 6 before you write a type,
a message or a test, and the section of the area you change.

| Area | Where | CONVENTIONS.md |
| --- | --- | --- |
| Identifiers, enumerations, element types | `WWCP_S2/DataStructures` | §1–§5, §7 |
| The 36 S2 JSON messages and their parser | `WWCP_S2/Messages` | §8, §9 |
| Session: one ReceptionStatus per message, message rules, control types | `WWCP_S2/Session` | PLAN.md §3 |
| WebSocket transport | `WWCP_S2/WebSockets` | PLAN.md, phase 4 |
| S2 Connect: pairing, session initiation, discovery, stores, certificates | `WWCP_S2/Connect` | §10–§14, §16 |
| Nodes that put it all together | `WWCP_S2/Node`, runnable in `WWCP_S2_Samples` | §15 |
| Embedded normative schemas and OpenAPI files | `WWCP_S2/Schemas` | THIRD-PARTY-NOTICES.md |
| Tests, in folders named as in the library | `WWCP_S2Tests` | §6 |
| Layering, public API and conformance document, each held by a test | `WWCP_S2Tests/Architecture` | §17 |
| Why it is built this way, and what is still open | [PLAN.md](PLAN.md) (§2, §3, §11) | |

The tests against s2-python, s2-rust, s2auth and the ElaadNL CEM library live in
[S2ConformanceTests](https://github.com/OpenChargingCloud/S2ConformanceTests), which has this
repository as a submodule.

## Build and test

Four more repositories have to be checked out beside this one:

```
<parent>/
├── WWCP_S2/
├── Styx/
├── Hermod/
├── MetrologicalCBOR.NET/
└── TOTP.NET/
```

```
dotnet build WWCP_S2.slnx
dotnet test  WWCP_S2Tests/WWCP_S2Tests.csproj --filter "TestCategory!=Timing&TestCategory!=Multicast"
```

- **Warnings are errors**, a missing XML documentation comment in the library included.
- The filter is the one of the CI. `Multicast` needs a network that delivers multicast, `Timing` is
  for tests that depend on the real clock. The nightly run has both.
- CI builds and tests on Windows and on Debian 13. Sockets, certificates and file permissions differ
  between the two, so do not take a green run on one for both.

Two files are compared by a test and regenerated on purpose, never edited by hand. Read the diff
before you commit it:

| File | Regenerate with | By running |
| --- | --- | --- |
| `WWCP_S2Tests/Architecture/PublicAPI.baseline.txt` | `S2_UPDATE_PUBLIC_API=1` | `PublicAPI_MatchesTheBaseline` |
| `CONFORMANCE.md` | `S2_UPDATE_CONFORMANCE=1` | `ConformanceDocument_MatchesTheTests` |

## Rules to keep

- **The specification decides**, not another implementation and not what the code does today. Quote
  the section in the comment, and tag the test with the rule it exercises: `[S2C("Pairing.8A")]`.
- **Wire names are verbatim**, the misspelled ones of the schemas too (`supported_commodites`,
  `NOT_CONTROLABLE`). Do not correct them. The embedded schemas and OpenAPI files are unmodified
  copies, do not edit them either.
- **Layers point one way:** data model and messages, then session, then S2 Connect, then nodes.
  `LayeringTests` checks it.
- **Tokens, challenges and pairing codes are credentials.** They come from `TokenGenerator`
  (`System.Random` is banned in the library), are compared in constant time, and never reach a log
  or an exception message. A new type that holds one redacts its own `ToString()`.
- **What a peer sends is hostile until it is checked.** Put a limit on everything a peer can make
  grow. Every S2 Connect route passes the rate limit and the size limit before it parses anything.
- **Fix a bug of Hermod or Styx there**, not with a workaround here.
- **No unpublished project may become a NuGet dependency.** The references to Styx and Hermod keep
  `PrivateAssets="all"`; the CI checks the package.

## Write tests

- Add a test that fails without the change, and see it fail.
- Take a TCP port from `TestPorts.FreePort()`, never from a throwaway listener on port 0.
- Use `FakeTimeProvider` where time matters, and wait for the event a test checks instead of
  sleeping.
- What the receiving side of an `S2Session` updates after its ReceptionStatus is not there yet when
  the sender has the status. Wait for it.
- A flaky test is a finding until proven otherwise: reproduce it before you call it timing.
  Several were races in the library.

## Pins

`.github/pins.env` names the commits of Styx, Hermod, MetrologicalCBOR.NET and TOTP.NET that CI
builds against, as full SHAs. Move them deliberately, after the suite is green against the new ones,
and record it in the changelog. S2ConformanceTests pins the same commits as submodules: keep both
equal, and push this repository first.

## Style

Follow the code around you: framework type names (`String`, `Int32`, `Boolean`), parameters of
public members in PascalCase, aligned columns, `#region` blocks, block-scoped namespaces, one public
type per file. New files start with the AGPL header of the existing ones. A comment says why, not
what.

## Prepare the change

- Update what the change makes wrong: [CHANGELOG.md](CHANGELOG.md) always,
  [CONVENTIONS.md](CONVENTIONS.md) and [README.md](README.md) when they are affected.
- Vulnerabilities are reported privately, and so are their details: see [SECURITY.md](SECURITY.md).
- Stage files by name. Do not commit or push without being asked to.
- State which checks you ran, with the numbers, and which you left out.

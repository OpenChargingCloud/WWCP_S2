# Changelog

All notable changes to WWCP S2 are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/); the library uses semantic versioning
independent of the S2 JSON and S2 Connect versions it implements.

## [Unreleased]

### Added

- Phase 0: project foundation – `Directory.Build.props` (warnings as errors, recommended analyzers,
  XML docs), library/test/samples projects, embedded s2-json v1.0.0 schemas and s2-connect v1.0
  OpenAPI files (Apache-2.0, see `THIRD-PARTY-NOTICES.md`), `Version`, `S2ConnectDefaults`,
  `S2ParserOptions`, banned-API list, test categories, `[S2C]` conformance traceability attribute,
  layering architecture test, GitHub Actions CI with pinned Styx/Hermod checkouts.
- Phase 1: the complete S2 JSON v1.0.0 data model – 14 typed identifiers, 13 enumerations
  (extensible predefined-string structs with `IsKnown`), `Duration`, the common types and the
  PEBC/PPBC/OMBC/FRBC/DDBC element types with constructor validation of the schema constraints and
  the semantic rules of the schema descriptions; `S2JSONExtensions` (RFC 3339 timestamps, options-aware
  parsing of nested objects, arrays, identifiers and enumerations, additional-property check).
- Phase 2: all 36 S2 JSON messages (`AS2Message`, `IRevokable`, `IInstruction`), `S2MessageParser`
  with the ReceptionStatus error mapping (`S2ParseError`), documentation-example round-trip tests.
- Phase 3: the transport-agnostic session layer – `IS2Medium` / `InMemoryS2Medium`, `S2Session`
  (ordered single-consumer pipeline, exactly one ReceptionStatus per message, reception-status
  correlation with `TimeProvider` timeouts, message rules per state and direction, plain-mode
  Handshake negotiation incl. the legacy `0.0.2-beta` version, control-type activation and handlers,
  revocation and instruction bookkeeping in `S2ObjectRegistry`).

- Phase 4: the WebSocket transport on Hermod – `S2WebSocketServer` (single-use bearer
  communication tokens via `CommunicationTokenStore` or a custom validator, 401 with
  `WWW-Authenticate: Bearer` on rejection, optional path check, permessage-deflate, pings every
  30 s, one `S2Session` per accepted connection with `OnSessionStarted`/`OnSessionEnded`),
  `S2WebSocketClient` (bearer token, deflate, pings, no transport-level reconnect,
  `ConnectSessionAsync` returning the started session), the `IS2Medium` adapters
  `S2WebSocketServerMedium`/`S2WebSocketClientMedium`, and in-process tests over real TCP.

- Phase 5: the S2 Connect data model and crypto primitives (namespace `…S2.Connect`) – `Node_Id`
  and `EndpointRecord_Id` (UUIDs), `NodeIdAlias`, `PairingToken` (dynamic/static rules, confusion-free
  alphabet, redacted `ToString`), `PairingCode` (split at the dash), `PairingAttemptId`, the Base64
  secrets `AccessToken`, `CommunicationToken`, `HmacChallenge`, `HmacChallengeResponse` (verbatim wire
  text, constant-time comparison), `CertificateFingerprint`, `CountryCode`, `S2BaseURL` (https, trailing
  slash, no API version), `PairingTarget`, the eight enumerations of the OpenAPI files, the DTOs of the
  pairing, session-initiation and registry APIs (`NodeDescription`, `EndpointDescription`,
  `ConnectionDetails`, `RequestPairingRequest`/`Response`, …, `WebSocketCommunicationDetails`,
  `EndpointRecord`), `ChallengeResponse` (`HMAC(C, T || F)` / `HMAC(C, T || D)` with IDNA domain
  normalisation, verified against independently computed known-answer vectors) and `TokenGenerator`.
  `S2ParserOptions.AllowInsecureURLs` admits `http://`/`ws://` for tests only.

- Phase 6: the S2 Connect pairing server (namespace `…S2.Connect`) – `PairingServerAPI` on Hermod's `HTTPAPI`
  (version index, requestPairing / requestConnectionDetails / postConnectionDetails / finalizePairing with the exact
  `PairingResponseErrorMessage` values, bearer `pairingAttemptId`, byte-identical replay of duplicate requests, 403 on a
  wrong challenge response, 400 on invalid interactions, the mandatory per-node one-second delay via `PairingRateLimiter`
  with 503 beyond the queue limit, 15 s attempt window, audit events), `PairingAttempt` state machine, `LocalEndpoint` /
  `HostedNode` (own dynamic/static and entered pairing tokens, node ID aliases, readiness), `CommunicationRole` mapping
  table, the persisted `Pairing`, `IS2Store` with `InMemoryS2Store` and a store contract test suite, the LAN-only
  operations (endpoint, nodes, preparePairing, cancelPreparePairing, waitForPairing; 404 on WAN endpoints) guarded by
  `ISubnetPolicy` / `SubnetCheck` (IPv4/IPv6, IPv4-mapped, loopback, link-local scope), and `LongPollingServer`
  (25 s window, one action per client node, automatic description requests, 503 while unavailable); transport
  independent `PairingServerResult` methods next to the HTTP handlers; tests over real HTTP with a plain `HttpClient`.

- Phase 7: the S2 Connect pairing client – `PairingClient` on Hermod's `AHTTPClient` (version index and
  selection, the complete pairing interaction with every client check of the specification as an explicit
  `PairingClientOutcome`, best-effort `finalizePairing(success = false)`, 503 retries, the 15 s client deadline,
  LAN and WAN challenge-response formulas, observation of the TLS server certificate fingerprint, the LAN-only
  operations endpoint/nodes/preparePairing/cancelPreparePairing/waitForPairing), `PairingClientOptions`,
  `PairingClientResult` / `ClientOperationResult<T>`, `LongPollingClient` (the client policy table of the
  specification, automatic pairing on `requestPairing`, `NoValidTokenOnPairingClient` reporting) with
  `LongPollingClientOptions`, and `LocalEndpoint.CACertificateFingerprint`; tests of client and server in-process
  over real HTTP plus a tampering fake server.

- Phase 8: session initiation, unpairing and reconnection – the `IS2Store` operations for token rotation
  (`PendingAccessToken`, activation in one operation, candidate tokens, `UnpairAsync` with tombstones),
  `SessionInitiationServerAPI` on Hermod's `HTTPAPI` (version index, initiateSession with the check order of the
  specification and `NoLongerPaired` before the 401 checks, confirmAccessToken activating the pending token and issuing a
  single-use communication token with an `S2ConnectSessionIdentity` for the WebSocket server, unpair, server-initiated
  unpairing), the shared client base `AS2ConnectClient`, `SessionInitiationClient` (candidate tokens, persisted pending
  token before confirmation, activation after the 200 of step 7, `ConnectAsync` opening the `S2WebSocketClient`,
  `UnpairAsync` with local cleanup), `ReconnectStrategy` (exponential back-off of the specification) and
  `ReconnectingSessionClient` (reconnection through session initiation, RECONNECT/TERMINATE handling, stop on
  `NoLongerPaired`); tests over real HTTP and WebSockets in-process.
- Phase 9: discovery – in Hermod (a separate contribution, `Hermod/DNS/Multicast/`) Multicast DNS (RFC 6762) and DNS-SD
  (RFC 6763): `MulticastDNSMessage`, `IMulticastDNSTransport` with the UDP transport and an in-memory network,
  `MulticastDNSResponder` (probing, announcing, known-answer suppression, additional records, rate limit, legacy unicast,
  NSEC negative answers, goodbye packets, conflict detection), `MulticastDNSClient : IDNSClient` with cache and the DNS-SD
  `MulticastDNSBrowser`, `HybridDNSClient` for `.local` names, multi-string `TXT` records and `DNSServiceName` owners for
  `PTR`/`TXT`; in WWCP_S2 the S2 Connect DNS-SD layer: `S2DNSSDTXTRecord`, `S2ServiceAdvertisement`,
  `S2DiscoveredEndpoint`, the `IServiceDiscovery` seam with `DNSSDServiceDiscovery` (advertiser and browser on Hermod's
  Multicast DNS, hybrid DNS client for the S2 Connect clients) and `InMemoryServiceDiscovery`, `EndpointAdvertiser`
  (publishes a LAN endpoint while a hosted node is ready for pairing), and the WAN endpoint registry: `WANRegistryQuery`,
  `WANRegistryClient` and the reference `WANRegistryAPI` with `InMemoryWANRegistry`; tests on the in-memory Multicast DNS
  network (discovery → pairing through `hostname.local`) and, in the `Multicast` category, over real UDP sockets.
- Phase 10: the node layer and the samples – `AS2Node` composing the S2 Connect pairing server/client, session
  initiation server/client, WebSocket server/client, DNS-SD advertiser and reconnecting session clients from the
  deployment and role, with automatic session establishment on pairing and the specification's shutdown order
  (withdraw DNS-SD → stop accepting pairing → close sessions → stop servers → flush store); `RMNode` (publishes its
  ResourceManagerDetails, offers control types) and `CEMNode` (selects a control type, supervises sessions, revokes
  objects); the FRBC control-type handlers `FRBCResourceManager` and `FRBCEnergyManager`; the persistent
  `JSONFileS2Store` (atomic temp-file writes, `formatVersion`, `ISecretProtector` hook, passes the store contract
  tests); and the `WWCP_S2_Samples` console apps (`EVChargerRM`, `PVRM`, `MinimalCEM`, `PairingTool` and a `demo`
  running a CEM and an EV charger end to end in-process). LAN-LAN end-to-end tests over real HTTP and WebSockets.
- Phase 11a: security hardening – the D13 spike settled the TLS chain question by measuring what a Hermod server
  actually transmits (nothing beyond the leaf), so S2 Connect LAN endpoints present a self-signed server certificate
  that is its own CA and peers pin its SHA-256; `TLSProfiles` (TLS 1.3 / 1.3+1.2, AEAD cipher suites, no cipher policy
  on Windows), `SelfSignedCA` on Hermod's `PKIFactory` (self-signed server certificates with the mDNS host name as
  subject alternative name, and a root CA for out-of-band deployments), `CertificatePinStore` (several pinned
  fingerprints per domain name for planned rotation, constant-time comparison, JSON persistence) and
  `S2CertificateValidator` (pin match before system trust, validity window, host name, and the D13 rule that only a
  self-signed certificate may be pinned); wired through `AS2ConnectClient.CertificateValidator` and `AS2Node`, which
  pins the peer's certificate fingerprints after a successful pairing and enforces them on every later connection.
- Phase 11a (continued): denial-of-service hardening and the redaction layer – `S2RequestRateLimiter`, a per-remote-address
  token bucket in front of every route of the pairing and the session initiation server (refused before parsing, store
  access and cryptography; bounded number of buckets; 503 with `Retry-After` by default, 429 on request; 300 requests per
  minute for pairing, 120 for session initiation, 300 for the WAN registry API; the clients retry a 429 exactly like a 503, honouring `Retry-After`), request size limits at the HTTP server (`S2NodeOptions.MaxHTTPBodySize`,
  1 MiB) and inside each API (`MaxRequestBodySize`, 64 KiB, answered with 413 in the S2 error shape; the announced
  `Content-Length` is refused before authentication and parsing, and that answer closes the connection instead of
  draining the oversized body), WebSocket message
  size limits on both sides (`MaxWebSocketMessageSize`, 1 MiB, closing with 1009), and `S2LogRedaction` /
  `S2RedactingLogger` / `S2RedactingLoggerFactory`, which mask secret JSON properties, `Authorization` headers and
  `name=value` pairs in the structured state of every log entry and render its message from the redacted values; `AS2Node` wraps the
  logger factory it is given, so all its components log redacted (`S2NodeOptions.RedactSecretsInLogs`, default true).
  `S2LogRedaction.Fingerprint` gives audit records a truncated SHA-256 reference to a token. Covered by fuzz and negative
  suites for both APIs and the message parser, and by an end-to-end test that greps the log of a complete pairing,
  session and unpairing run for every secret it knows. A peer announcing an access token below the 32 bytes the
  specification recommends is accepted ("should", not "must") but logged as weak.

- Phase 12: documentation, public API baseline and packaging – a `README.md` written for someone who has not read the
  plan (quick starts for a resource manager, a customer energy manager and plain S2 JSON over WebSockets, the
  architecture and its layering rule, a feature matrix that names what is not implemented, the deployment and port
  table, the security defaults, and how to build, test and package), `PublicAPITests` with the checked-in
  `PublicAPI.baseline.txt`, which renders every public and protected member of the library as text so that an API
  change appears as a reviewable diff in the commit that causes it (regenerate with `S2_UPDATE_PUBLIC_API=1`), and the
  NuGet package: README, third-party notices, XML documentation, a `.snupkg` symbol package, SourceLink and a
  deterministic CI build; and `CONFORMANCE.md`, the traceability from the normative rules of S2 Connect and of
  PLAN.md §3.3 to the tests that exercise them, generated by `ConformanceDocumentTests` from the `[S2C]`
  properties the tests carry and compared on every run like the API
  baseline, so a rule that loses its last test shows up as a diff. CI and nightly now follow the Hermod and Styx workflows (`windows-latest` and Debian 13 in a
  `debian:13` container, TRX artefacts), the nightly runs the `Timing` category, probes `Multicast` informationally and
  reports how far the pinned Styx and Hermod revisions have drifted from their `master`, and a `Package` step builds and
  checks the package on every push.
- The nightly opens an issue labelled `upstream drift` when WWCP S2 no longer builds or passes against the `master` of
  its sibling repositories, keeps it up to date and closes it once that works again. Before, such a night looked green.

- The control-type handlers of the four remaining control types: `PEBCResourceManager`/`PEBCEnergyManager`,
  `PPBCResourceManager`/`PPBCEnergyManager`, `OMBCResourceManager`/`OMBCEnergyManager` and
  `DDBCResourceManager`/`DDBCEnergyManager`. All five control types now have both sides, and they share the shape of
  the FRBC pair: the RM side sends what the control type opens with when the CEM selects it (`PEBC.PowerConstraints`,
  `PPBC.PowerProfileDefinition`, `OMBC`/`DDBC.SystemDescription`), forwards the CEM's instructions to a callback and
  acknowledges each with an `InstructionStatusUpdate` NEW unless the callback rejected it; the CEM side raises the RM's
  messages as events and caches the last of each until the control type is deactivated. Where the control types differ,
  the handlers do too: PPBC carries three instructions (schedule, start and end interruption),
  `PEBCResourceManager.SendPowerConstraintsAsync` replaces the power constraints during a session, and
  `PEBCEnergyManager` keeps every energy constraint rather than only the last, because several are valid at once.
  The `PVRM` sample is no longer a skeleton: it registers a `PEBCResourceManager` for a 4 kWp inverter whose feed-in the
  CEM may curtail. 31 tests drive the four pairs over real sessions.

### Changed

- Targets .NET 11 (`net11.0`), as Styx and Hermod do since Styx `2874a327`; CI and nightly install the .NET 11 SDK,
  and the pins move to Styx `a6b9f9fb` and Hermod `4b8be28a`. The explicit reference to
  `Microsoft.Extensions.Logging.Abstractions` is gone: .NET 11 provides it, and the SDK prunes it (NU1510), so the
  package no longer declares it as a dependency.
- Follows Hermod `86b8b083`, where `IPAddress` is one value (IPv4 or IPv6) in place of the interface `IIPAddress`:
  every public signature that took or returned `IIPAddress` now uses `IPAddress` (a struct, so an optional one is
  `IPAddress?`); the pins move to Styx `ff807a46` and Hermod `d27b68b0`.
- Follows Hermod `33faf1cc`, where `MaxNumberOfRetries` counts retries instead of attempts: the S2 Connect clients
  pass 0 instead of 1, so every request is still sent exactly once and a retry stays WWCP S2's own decision. The pins
  move to Styx `cbc88e19` and Hermod `67cf52e5`; the test project takes JsonSchema.Net 9.7.0,
  Microsoft.Extensions.TimeProvider.Testing 11.0.1, Microsoft.NET.Test.Sdk 18.12.0 and NUnit3TestAdapter 6.3.1.
- Follows Styx `47306f84`, which references MetrologicalCBOR.NET as a sibling directory: a checkout needs that
  repository beside Styx, Hermod and WWCP S2, and CI and nightly pin it too (`82cc7c10`). The pins move to Styx
  `60fc2215` and Hermod `48b0e6c2`, whose `WebSocketClient.Connect` may return no connection; `S2WebSocketClient` then
  throws its `S2WebSocketConnectException` as for every other failed upgrade.
- Follows Hermod `8f6fab38`, which references TOTP.NET as a sibling directory: a checkout needs that repository beside
  Styx, Hermod, MetrologicalCBOR.NET and WWCP S2, and CI and nightly pin it too (`e19a7f1c`). The pins move to Styx
  `912fe0bb`, Hermod `9ac6a4c9` and MetrologicalCBOR.NET `981677c7`. WWCP S2 uses no TOTP itself.
- The pins move to Hermod `499ab033`, MetrologicalCBOR.NET `02d0f14b` and TOTP.NET `e22aef5e`; the test project takes
  JsonSchema.Net 9.7.3, Microsoft.Extensions.TimeProvider.Testing 11.1.0, Microsoft.NET.Test.Sdk 18.13.0,
  NUnit.Analyzers 4.16.0 and NUnit3TestAdapter 6.4.0.
- The pins move to Styx `677bee7a`, Hermod `d3f0f0a6` and MetrologicalCBOR.NET `90f892f0`; nothing in WWCP S2 had to
  change for them.
- `AGENTS.md` tells a coding agent where things are, how to build and test, and which rules to keep; `CLAUDE.md`
  imports it.
- The pins move to Hermod `ddb5d7f3` and MetrologicalCBOR.NET `03376915`; nothing in WWCP S2 had to change for them.
  A server of Hermod has its port for itself now, on Windows too. Of a port that is taken Windows may therefore say
  `AccessDenied` instead of `AddressAlreadyInUse`. A server on 127.0.0.1 names its port before it is started.
- The test project takes NUnit 5.1.0 and NUnit.Analyzers 4.17.0.

### Fixed

- The generated NuGet package no longer declares the sibling source projects as dependencies. `dotnet pack` had
  inferred `org.GraphDefined.Vanaheimr.Hermod 1.0.0`, which does not exist, and `Styx 1.0.0` – an id that on
  nuget.org belongs to an unrelated library by another author, so an installed package would have failed to restore and
  could have resolved to a foreign assembly the day that version appeared. Both references are private now, the CI
  package step verifies it, and a `buildTransitive` target explains the two assemblies a consumer has to supply
  (`S2NUG001`).
- A received `initiateSessionUrl` without a trailing slash is accepted and completed with it, instead of failing the
  pairing after `requestConnectionDetails`. S2 Connect 1.0.0 makes the slash a "must" only of the pairing URL (and of
  the `longpollingUrl` and the registry's `pairingUrl`); of the `initiateSessionUrl` only its example has one. The URLs
  this library writes keep the slash. Found with the S2 CEM library of the ElaadNL Residential Flexibility initiative,
  which sends `…/api/s2_pebc/connection`.
- `S2Session.OnClosed` reports why the session closed itself even when the peer is faster. After a handler threw, or
  when a plain-mode RM offered no common version, the session told the peer first and closed second; a peer that closed
  the medium in between replaced the reason with its own, and the failed handler was no longer visible in it.
- A handler that throws an `OperationCanceledException` of its own, such as the timeout of an HTTP request, no longer
  stops `S2Session` silently. The session took it for its own cancellation and ended the receive loop, but stayed
  connected and answered nothing any more. It is a failed handler now: `PERMANENT_ERROR`, then the session closes. The
  same holds for a control-type handler that times out while it is activated.
- A `SessionRequest` is no longer lost when the peer closes right after sending it. The close ended the receive loop
  before the request was processed, so `OnSessionRequest` was never raised and `ReconnectingSessionClient` treated a
  `RECONNECT` as a lost connection: it waited for its back-off instead of reconnecting at once. `AS2Node` itself sends
  exactly this sequence when it unpairs.
- An `InstructionStatusUpdate` is no longer rejected when the RM is faster than the CEM's own send. `S2Session`
  registered an instruction only after the medium had returned, so an RM that answered before that referred to an
  "Unknown instruction": the CEM answered `INVALID_CONTENT` and never raised the update. The same happened to an
  instruction for a system description the RM had just sent. Both are registered before the send now, as
  `SelectControlType` already was, and taken back when the message was not sent.
- A pending access token is confirmed exactly once, also by concurrent requests. `SessionInitiationServerAPI` looked the
  token up and activated it in two steps, and the store accepts the activation of a token that is already active, so
  several simultaneous `confirmAccessToken` requests could each obtain a communication token and raise
  `OnAccessTokenActivated`. The confirmations of one pair run one after another now, and the later ones are answered
  401. This holds within one server; several servers sharing a store of their own still need it to be guarded there.
- The nightly's drift report names the upstream commits again. The container had no git, so `actions/checkout`
  downloaded archives and reported no commit; the column was empty.
- The tests no longer fail now and then with "Address already in use". A test server took a port of the ephemeral range
  that had been free a moment ago, and another process could get it before the server did. `TestPorts` hands out ports
  below that range and reserves them against other test runs.

### Fixed (after the phase 0–3 code review)

- Timestamps are parsed strictly as RFC 3339 (lower-case `t`/`z` accepted, time-only or textual dates
  rejected) and serialised with at most six fractional digits.
- JSON numbers must be finite (`NaN`/`Infinity` literals and out-of-range integers are rejected);
  `NumberRange` and `FRBC.StorageStatus` reject non-finite values; `Duration` rejects values beyond `TimeSpan`.
- Identifiers and enumeration values are never trimmed, so an echoed `subject_message_id` always equals
  the peer's `message_id`.
- `S2MessageParser` reports a missing `message_type` as `INVALID_MESSAGE` against the `message_id` when
  one is present; a malformed `ReceptionStatus` is flagged and never answered by the session.
- `S2Session` subscribes to the medium in its constructor (messages arriving before `StartAsync` are
  queued), activates the control type before the CEM's `SelectControlType` is on the wire, deactivates
  the old control-type handler before clearing the registry and on close, and enforces the
  "currency mandatory when costs are published" rule.

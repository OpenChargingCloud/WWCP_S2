# Security Policy

We take security very seriously, continuously review security vulnerabilities within the code,
and try to provide fixes in a timely manner.

S2 Connect is a security protocol: pairing tokens, HMAC challenge responses, access tokens and
communication tokens are credentials. Please read the "Security (normative)" section of the
S2 Connect specification (https://docs.s2standard.org/s2-connect/1.0.0/) and the redaction
rules in `PLAN.md` §3.6 before reporting or fixing an issue in these areas.

## Known limitations

* **Secrets are stored in clear text by default.** `JSONFileS2Store` persists the access token of
  every pairing and every pending access token, and its `ISecretProtector` hook defaults to a
  no-op. Anyone who can read that file can impersonate a paired node until the token is rotated,
  so protect it with file permissions and, where it matters, an encrypted file system - or plug in
  your own protector. See `PLAN.md` §11 for the open design question behind this.

## Reporting Security Vulnerabilities

**Please do not open a public issue for a vulnerability.** A device that speaks S2 Connect cannot
be updated the moment an issue appears, so publishing the details first helps an attacker more
than it helps us.

Send your report to **github@graphdefined.com** instead. It helps to include:

* the affected commit or package version, and the component (pairing, session initiation,
  WebSocket transport, long-polling, discovery, stores, …),
* what an attacker needs - a position on the same LAN, a valid pairing, nothing at all - and what
  they gain,
* the steps, a request sequence or a test that reproduces it, with all tokens and secrets removed
  or replaced.

We will get back to you and agree with you on when and how the vulnerability is published.

If the weakness is in the S2 Connect specification itself or in another implementation, tell us
too when WWCP S2 is affected, but please also report it to the project concerned. A bug that has
no security impact is welcome in the Issues section of this repository.

## Supported versions

There is no published release yet. Fixes go to the `master` branch.

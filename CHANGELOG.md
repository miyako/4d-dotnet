# Changelog

## 0.1.0-alpha (unreleased)

- Initial SDK scaffold: `FourD.Core`, `FourD.Maui`, `FourD.Offline`,
  `FourD.CodeGen`, `FourD.CodeGen.Tool`, `FourD.Maui.Controls`, `FourD.Templates`.
- REST/ORDA transport, session/cookie lifecycle, catalog, dynamic and typed queries,
  entity CRUD, functions, upload and authenticated media.
- SQLite offline cache, sync definitions, snapshots and durable outbox.
- Catalog-driven source generator and CLI.
- Unit tests (fake transport/SQLite), contract fixtures and schemas, build/test/pack scripts and
  a protocol-capture harness.
- Compatibility ledger, support matrix, guides and template/sample documentation.
- All wire contracts that have not been captured from a real 4D Server are marked
  `Provisional` in `docs/compatibility/ledger.md`; QMobile operations remain `Unsupported`.

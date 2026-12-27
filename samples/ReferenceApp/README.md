# Reference workflow

`ReferenceWorkflow` is a buildable, platform-neutral implementation of the reference app's
non-UI scenarios: named profile clients, sign-in/restore, catalog inspection, filtered and paged
lists, detail with relation expansion, CRUD, exposed functions, authenticated media, upload,
offline cache reads, sync pull, queued updates, outbox processing, conflict/rejected inspection
and rejected-task edit/retry.

The MAUI client is `samples/MauiSample`; a page injects `ReferenceWorkflow` from DI. Device-only
criteria (picker UI, native cookie behavior, WebView context, trimmed release, QMobile actions)
cannot be validated without the MAUI workload and a real 4D Server and are intentionally not
claimed.

Identity/profile isolation is demonstrated by the per-user, per-installation offline partition:
switch profile or user, then create a new `ReferenceWorkflow`; the new partition has its own file.
Cache cleanup/sign-out retention must follow the application's privacy policy.

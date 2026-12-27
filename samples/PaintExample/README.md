# Paint example (skeleton)

This directory documents the intended paint/photo workflow using only verified SDK seams; it is
not a runnable app because the 4D Server child data class and upload contract are not part of
this repository.

```csharp
// 1. Fetch a photo as an authenticated same-origin stream.
var media = await client.DownloadAsync("/rest/$media/Photo(42)/picture");
await using var file = File.Create(localPath);
await media.Content.CopyToAsync(file);

// 2. Upload a new picture (provisional upload contract).
await using var upload = File.OpenRead(localPath);
var uploaded = await client.UploadAsync(upload, "picture.jpg", "image/jpeg");

// 3. Apply a server-defined action through an exposed function.
var result = await client.DataClass("Painting")
    .InvokeFunctionAsync("applyStroke", new object?[] { 42, stroke });
```

Offline edits are enqueued through `FourDOfflineManager.EnqueueAsync`; never write directly to
the server cache. Verify upload URLs and action result envelopes against your server version
before shipping.

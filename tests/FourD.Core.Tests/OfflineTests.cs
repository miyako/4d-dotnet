using System.Text.Json;
using FourD.Core;
using FourD.Offline;
using Xunit;

namespace FourD.Tests;

public sealed class OfflineTests
{
    private static async Task<(FourDOfflineManager Manager, FourDOfflineStore Store, string Root)> OpenAsync(
        string user = "alice", string installation = "install-1")
    {
        var transport = new FakeTransport((request, context) =>
            FakeTransport.Json(200, new { __entities = Array.Empty<object>(), __COUNT = 0 }));
        var client = new FourDClient(TestProfiles.Create(), transport);
        // Establish user identity used by partition identity.
        await client.SessionManager.SignInAsync(FourDCredentials.FromDirectory(user, "pw"));
        var root = Path.Combine(Path.GetTempPath(), "fourd-tests-" + Guid.NewGuid().ToString("N"));
        var manager = await FourDOfflineBootstrap.CreateAsync(client, new FourDSyncOptions(), root, installation);
        return (manager, manager.Store, root);
    }

    [Fact]
    public void Partition_key_changes_with_every_identity_component()
    {
        var baseline = new FourDPartition("profile", "app", "alice", "i1").Key;
        Assert.NotEqual(baseline, new FourDPartition("profile2", "app", "alice", "i1").Key);
        Assert.NotEqual(baseline, new FourDPartition("profile", "app2", "alice", "i1").Key);
        Assert.NotEqual(baseline, new FourDPartition("profile", "app", "bob", "i1").Key);
        Assert.NotEqual(baseline, new FourDPartition("profile", "app", "alice", "i2").Key);
        Assert.Equal(32, baseline.Length);
    }

    [Fact]
    public async Task Cached_entities_are_isolated_per_partition_file()
    {
        var a = await OpenAsync("alice", "device-A");
        var b = await OpenAsync("alice", "device-B");
        try
        {
            await a.Store.PutEntityAsync("Customer", "1", "s1",
                JsonSerializer.SerializeToElement(new { __KEY = "1", name = "Alice" }));
            Assert.NotNull(await a.Manager.ReadCachedEntityAsync("Customer", "1"));
            Assert.Null(await b.Manager.ReadCachedEntityAsync("Customer", "1"));
            Assert.NotEqual(a.Manager.Partition.FileName, b.Manager.Partition.FileName);
        }
        finally
        {
            await a.Manager.DisposeAsync();
            await b.Manager.DisposeAsync();
            TryDelete(a.Root);
            TryDelete(b.Root);
        }
    }

    [Fact]
    public async Task Outbox_enforces_state_transitions_and_edits_rejected()
    {
        var opened = await OpenAsync();
        try
        {
            var id = await opened.Store.EnqueueAsync(FourDOperationKind.Update, "Customer", "Update",
                "{}", JsonSerializer.SerializeToElement(new { name = "A" }));
            Assert.True(await opened.Store.TryBeginSendAsync(id));
            await opened.Store.TransitionAsync(id, FourDOutboxState.Rejected, "validation");
            Assert.False(await opened.Store.TryBeginSendAsync(id));
            await opened.Store.EditRejectedAsync(id, JsonSerializer.SerializeToElement(new { name = "B" }));
            await opened.Store.ResubmitAsync(id);
            var op = await opened.Store.GetOperationAsync(id);
            Assert.Equal(FourDOutboxState.Pending, op!.State);
        }
        finally
        {
            await opened.Manager.DisposeAsync();
            TryDelete(opened.Root);
        }
    }

    [Fact]
    public async Task Sync_definition_parameters_come_only_from_userInfo()
    {
        var opened = await OpenAsync();
        try
        {
            var sync = new FourDSyncOptions().Define("Order", d => d
                .Filter("customer = :1 AND year = :2")
                .ParametersFromUserInfo("customer", "year"));
            var definition = sync.Get("Order");
            var accessor = new FourDContextAccessor(TestProfiles.Create());
            accessor.SetUserInfo(new System.Text.Json.Nodes.JsonObject
            {
                ["customer"] = "C-1", ["year"] = 2026
            });
            var context = accessor.Current;
            var query = definition.ToQuery(context);
            Assert.Equal("customer = :1 AND year = :2", query.Filter);
            Assert.Equal(2, query.Parameters.Count);
            Assert.Equal("C-1", query.Parameters[0]!.ToString());
            Assert.Equal("2026", query.Parameters[1]!.ToString());
            var missing = new FourDContextAccessor(TestProfiles.Create());
            Assert.Throws<FourDOfflineException>(() => definition.ToQuery(missing.Current));
        }
        finally
        {
            await opened.Manager.DisposeAsync();
            TryDelete(opened.Root);
        }
    }

    [Fact]
    public async Task Snapshot_builds_from_catalog_and_installs_on_first_launch()
    {
        var transport = new FakeTransport((request, context) =>
        {
            if (request.RelativePath == "$catalog/$all")
                return FakeTransport.Json(200, new
                {
                    dataClasses = new[] { new { name = "Customer", attributes = new[] { new { name = "name" } } } }
                });
            return FakeTransport.Json(200, new
            {
                __entities = new[] { new { __KEY = "1", __STAMP = "s1", name = "Alice" } },
                __COUNT = 1
            });
        });
        var root = Path.Combine(Path.GetTempPath(), "fourd-snapshot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await using var client = new FourDClient(TestProfiles.Create(), transport);
            var sync = new FourDSyncOptions().Define("Customer", d => d.Filter(null));
            var snapshot = Path.Combine(root, "snapshot.db");
            await FourDSnapshotBuilder.BuildAsync(client, sync, snapshot);
            Assert.True(File.Exists(snapshot));
            var target = Path.Combine(root, "partition.db");
            await FourDSnapshotInstaller.InstallAsync(snapshot, target);
            Assert.True(File.Exists(target));
            Assert.True(new FileInfo(target).Length > 0);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Outbox_transition_table_blocks_invalid_jumps()
    {
        Assert.True(FourDOutboxTransitions.CanTransition(FourDOutboxState.Pending, FourDOutboxState.Sending));
        Assert.False(FourDOutboxTransitions.CanTransition(FourDOutboxState.Pending, FourDOutboxState.Applied));
        Assert.True(FourDOutboxTransitions.CanTransition(FourDOutboxState.Conflict, FourDOutboxState.Resolved));
        Assert.False(FourDOutboxTransitions.CanTransition(FourDOutboxState.Applied, FourDOutboxState.Pending));
    }

    private static void TryDelete(string path)
    {
        try { Directory.Delete(path, recursive: true); } catch { }
    }
}

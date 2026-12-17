using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Audit.Core;
using Audit.ImmuDB.Providers;
using Audit.IntegrationTest;
using ImmuDB;
using ImmuDB.Iam;

using NUnit.Framework;

namespace Audit.ImmuDB.UnitTest
{
    [TestFixture]
    [NonParallelizable]
    [Category(TestCommon.Category.Integration)]
    [Category(TestCommon.Category.ImmuDb)]
    public class ImmuDbDataProviderTests
    {
        private const string ServerUrl = "localhost";
        private const string UsernameVerified = "adminv";
        private const string UsernameUnverified = "adminu";
        private const string DatabaseVerified = "dbv";
        private const string DatabaseUnverified = "dbu";
        private const string Password = "adminpassword";
        
        [OneTimeSetUp]
        public async Task Setup()
        {
            // Try to connect with the default user
            var client = await ImmuClient.NewBuilder().Open();

            var dbs = await client.Databases();

            if (!dbs.Contains(DatabaseVerified))
            {
                await client.CreateDatabase(DatabaseVerified);
            }

            if (!dbs.Contains(DatabaseUnverified))
            {
                await client.CreateDatabase(DatabaseUnverified);
            }

            var users = await client.ListUsers();

            if (!users.Exists(u => u.Name == UsernameVerified))
            {
                await client.CreateUser(UsernameVerified, Password, Permission.PERMISSION_ADMIN, DatabaseVerified);
            }

            if (!users.Exists(u => u.Name == UsernameUnverified))
            {
                await client.CreateUser(UsernameUnverified, Password, Permission.PERMISSION_ADMIN, DatabaseUnverified);
            }

            await client.Close();
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            ImmuDbDataProvider.HandleProcessExit();
        }

        [SetUp]
        public void SetUp()
        {
            Audit.Core.Configuration.Reset();
        }

        [Test]
        public async Task TestDefaultConstructor()
        {
            var dp = new ImmuDbDataProvider();

            var client = await dp.GetClientAsync(null);

            var dbs = await client.Databases();

            Assert.That(dbs, Does.Contain(DatabaseVerified));
            Assert.That(dbs, Does.Contain(DatabaseUnverified));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TestImmuDbDataProvider_InsertOnEnd(bool useVerified)
        {
            // Arrange
            var key = Guid.NewGuid().ToByteArray();
            var value = "TestEvent";

            var provider = new ImmuDbDataProvider(c => c
                .Database(useVerified ? DatabaseVerified : DatabaseUnverified)
                .Username(useVerified ? UsernameVerified : UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => key)
                .ValueSelector(ev => ev.EventType)
                .UseVerifiedMethods(useVerified)); 

            // Act
            var scope = AuditScope.Create(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnEnd,
                EventType = value
            });

            scope.Dispose();

            var eventId = scope.EventId as byte[];
            var client = provider.GetClientAsync(scope.Event).GetAwaiter().GetResult();
            var entry = client.Get(eventId!, 0UL).GetAwaiter().GetResult();

            // Assert
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Key, Is.EqualTo(key));
            Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes(value)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task TestImmuDbDataProvider_InsertOnEndAsync(bool useVerified)
        {
            // Arrange
            var key = Guid.NewGuid().ToByteArray();
            var value = "TestEvent";

            var provider = new ImmuDbDataProvider(c => c
                .Database(useVerified ? DatabaseVerified : DatabaseUnverified)
                .Username(useVerified ? UsernameVerified : UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => key)
                .ValueSelector(ev => ev.EventType)
                .UseVerifiedMethods(useVerified));

            // Act
            var scope = await AuditScope.CreateAsync(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnEnd,
                EventType = value
            });

            await scope.DisposeAsync();

            var eventId = scope.EventId as byte[];
            var client = await provider.GetClientAsync(scope.Event);
            var entry = await client.Get(eventId!, 0UL);

            // Assert
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Key, Is.EqualTo(key));
            Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes(value)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TestImmuDbDataProvider_InsertOnStartReplaceOnEnd(bool useVerified)
        {
            // Arrange
            var key = Guid.NewGuid().ToByteArray();
            var value = "TestEvent";

            var provider = new ImmuDbDataProvider(c => c
                .Database(useVerified ? DatabaseVerified : DatabaseUnverified)
                .Username(useVerified ? UsernameVerified : UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => key)
                .ValueSelector(ev => ev.EventType)
                .UseVerifiedMethods(useVerified));

            // Act
            var scope = AuditScope.Create(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnStartReplaceOnEnd,
                EventType = value
            });

            var eventId = scope.EventId as byte[];

            var client = provider.GetClientAsync(scope.Event).GetAwaiter().GetResult();
            
            var entryBefore = client.Get(eventId!, 0UL).GetAwaiter().GetResult();

            scope.Event.EventType = "new-event-type";

            scope.Dispose();

            var entryAfter = client.Get(eventId!, 0UL).GetAwaiter().GetResult();

            // Assert
            Assert.That(entryBefore, Is.Not.Null);
            Assert.That(entryAfter, Is.Not.Null);
            Assert.That(entryBefore.Key, Is.EqualTo(key));
            Assert.That(entryAfter.Key, Is.EqualTo(key));
            Assert.That(entryBefore.Value, Is.EqualTo(Encoding.UTF8.GetBytes(value)));
            Assert.That(entryAfter.Value, Is.EqualTo("new-event-type"u8.ToArray()));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task TestImmuDbDataProvider_InsertOnStartReplaceOnEndAsync(bool useVerified)
        {
            // Arrange
            var key = Guid.NewGuid().ToByteArray();
            var value = "TestEvent";

            var provider = new ImmuDbDataProvider(c => c
                .Database(useVerified ? DatabaseVerified : DatabaseUnverified)
                .Username(useVerified ? UsernameVerified : UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => key)
                .ValueSelector(ev => ev.EventType)
                .UseVerifiedMethods(useVerified));

            // Act
            var scope = await AuditScope.CreateAsync(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnStartReplaceOnEnd,
                EventType = value
            });

            var eventId = scope.EventId as byte[];

            var client = await provider.GetClientAsync(scope.Event);

            var entryBefore = await client.Get(eventId!, 0UL);

            scope.Event.EventType = "new-event-type";

            await  scope.DisposeAsync();

            var entryAfter = await client.Get(eventId!, 0UL);

            // Assert
            Assert.That(entryBefore, Is.Not.Null);
            Assert.That(entryAfter, Is.Not.Null);
            Assert.That(entryBefore.Key, Is.EqualTo(key));
            Assert.That(entryAfter.Key, Is.EqualTo(key));
            Assert.That(entryBefore.Value, Is.EqualTo(Encoding.UTF8.GetBytes(value)));
            Assert.That(entryAfter.Value, Is.EqualTo("new-event-type"u8.ToArray()));
        }

        [Test]
        public void TestImmuDbDataProvider_MultipleThreads()
        {
            var tasks = new Task[10];

            for (int i = 0; i < tasks.Length; i++)
            {
                int index = i;
                tasks[i] = Task.Run(() =>
                {
                    var key = Guid.NewGuid().ToByteArray();
                    var value = $"TestEvent{index}";
                    var provider = new ImmuDbDataProvider(c => c
                        .Database(DatabaseUnverified)
                        .Username(UsernameUnverified)
                        .Password(Password)
                        .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                        .KeySelector(_ => key)
                        .ValueSelector(ev => ev.EventType));
                    var scope = AuditScope.Create(new AuditScopeOptions()
                    {
                        DataProvider = provider,
                        CreationPolicy = EventCreationPolicy.InsertOnStartReplaceOnEnd,
                        EventType = value
                    });
                    Thread.Sleep(5);
                    scope.Dispose();
                    var eventId = scope.EventId as byte[];
                    var client = provider.GetClientAsync(scope.Event).GetAwaiter().GetResult();
                    var entry = client.Get(eventId!, 0UL).GetAwaiter().GetResult();
                    Assert.That(entry, Is.Not.Null);
                    Assert.That(entry.Key, Is.EqualTo(key));
                    Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes(value)));
                });
            }

            Task.WaitAll(tasks);

            foreach (var task in tasks)
            {
                Assert.That(task.IsCompletedSuccessfully, Is.True, "One or more tasks did not complete successfully.");

            }
        }

        [Test]
        public async Task TestImmuDbDataProvider_MultipleThreadsAsync()
        {
            var tasks = new Task[10];

            for (int i = 0; i < tasks.Length; i++)
            {
                int index = i;
                tasks[i] = Task.Run(async () =>
                {
                    var key = Guid.NewGuid().ToByteArray();
                    var value = $"TestEvent{index}";
                    var provider = new ImmuDbDataProvider(c => c
                        .Database(DatabaseUnverified)
                        .Username(UsernameUnverified)
                        .Password(Password)
                        .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                        .KeySelector(_ => key)
                        .ValueSelector(ev => ev.EventType));
                    var scope = await AuditScope.CreateAsync(new AuditScopeOptions()
                    {
                        DataProvider = provider,
                        CreationPolicy = EventCreationPolicy.InsertOnStartReplaceOnEnd,
                        EventType = value
                    });
                    await Task.Delay(5);
                    await scope.DisposeAsync();
                    var eventId = scope.EventId as byte[];
                    var client = await provider.GetClientAsync(scope.Event);
                    var entry = await client.Get(eventId!, 0UL);
                    Assert.That(entry, Is.Not.Null);
                    Assert.That(entry.Key, Is.EqualTo(key));
                    Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes(value)));
                });
            }

            await Task.WhenAll(tasks);
            
            foreach (var task in tasks)
            {
                Assert.That(task.IsCompletedSuccessfully, Is.True, "One or more tasks did not complete successfully.");

            }
        }

        [Test]
        public void TestImmuDbDataProvider_ClientCache()
        {
            var key = Guid.NewGuid().ToByteArray();
            var value = "TestEvent";
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => key)
                .ValueSelector(ev => ev.EventType));
            var scope1 = AuditScope.Create(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnEnd,
                EventType = value
            });
            scope1.Dispose();

            var eventId1 = scope1.EventId as byte[];
            var client1 = provider.GetClientAsync(scope1.Event).GetAwaiter().GetResult();
            var entry1 = client1.Get(eventId1!, 0UL).GetAwaiter().GetResult();
            var scope2 = AuditScope.Create(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnEnd,
                EventType = value
            });
            scope2.Dispose();
            var eventId2 = scope2.EventId as byte[];
            var client2 = provider.GetClientAsync(scope2.Event).GetAwaiter().GetResult();
            var entry2 = client2.Get(eventId2!, 0UL).GetAwaiter().GetResult();

            Assert.That(entry1, Is.Not.Null);
            Assert.That(entry2, Is.Not.Null);
            Assert.That(client1, Is.SameAs(client2), "The client instance should be reused between scopes.");
            Assert.That(client1.IsClosed, Is.False);
            Assert.That(client2.IsClosed, Is.False);

            ImmuDbDataProvider.ResetClientCacheAsync().GetAwaiter().GetResult();

            Assert.That(client1.IsClosed, Is.True);
            Assert.That(client2.IsClosed, Is.True);
        }

        [Test]
        public async Task TestImmuDbDataProvider_ClientCacheAsync()
        {
            var key = Guid.NewGuid().ToByteArray();
            var value = "TestEvent";
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => key)
                .ValueSelector(ev => ev.EventType));
            var scope1 = await AuditScope.CreateAsync(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnEnd,
                EventType = value
            });
            await scope1.DisposeAsync();

            var eventId1 = scope1.EventId as byte[];
            var client1 = await provider.GetClientAsync(scope1.Event);
            var entry1 = await client1.Get(eventId1!, 0UL);
            var scope2 = await AuditScope.CreateAsync(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnEnd,
                EventType = value
            });
            await scope2.DisposeAsync();
            var eventId2 = scope2.EventId as byte[];
            var client2 = await provider.GetClientAsync(scope2.Event);
            var entry2 = await client2.Get(eventId2!, 0UL);

            Assert.That(entry1, Is.Not.Null);
            Assert.That(entry2, Is.Not.Null);
            Assert.That(client1, Is.SameAs(client2), "The client instance should be reused between scopes.");
            Assert.That(client1.IsClosed, Is.False);
            Assert.That(client2.IsClosed, Is.False);

            await ImmuDbDataProvider.ResetClientCacheAsync();

            Assert.That(client1.IsClosed, Is.True);
            Assert.That(client2.IsClosed, Is.True);
        }

        [Test]
        public async Task TestImmuDbDataProvider_ConcurrentFirstCalls_OpenOneClient()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl)));
            var start = new TaskCompletionSource<bool>();
            var tasks = new Task<ImmuClient>[16];
            for (int i = 0; i < tasks.Length; i++)
            {
                tasks[i] = Task.Run(async () =>
                {
                    await start.Task;
                    return await provider.GetClientAsync(null);
                });
            }

            start.SetResult(true);
            var clients = await Task.WhenAll(tasks);

            foreach (var client in clients)
            {
                Assert.That(client, Is.SameAs(clients[0]), "Concurrent first calls should open a single client (and a single server session).");
            }

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbDataProvider_ClientCache_KeyIncludesServer()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            var providerA = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl)));
            // Same database and credentials, different server (no ImmuDB listening on this port)
            var providerB = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl).WithServerPort(3399)));

            var clientA = await providerA.GetClientAsync(null);
            ImmuClient clientB = null;
            try
            {
                clientB = await providerB.GetClientAsync(null);
            }
            catch (Exception)
            {
                // Expected: there is no server on that port
            }

            Assert.That(clientB, Is.Not.SameAs(clientA), "A provider pointing to a different server must not reuse the cached client.");

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbDataProvider_ConcurrentWrites()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .MaxBatchSize(16)
                .ConcurrentBatches(2)
                .BoundedQueueCapacity(256)
                .ValueSelector(ev => ev.EventType));

            var events = new AuditEvent[200];
            var tasks = new Task<object>[events.Length];
            for (int i = 0; i < events.Length; i++)
            {
                events[i] = new AuditEvent() { EventType = $"ConcurrentEvent{i}" };
                tasks[i] = provider.InsertEventAsync(events[i]);
            }
            var keys = await Task.WhenAll(tasks);

            var client = await provider.GetClientAsync(null);
            var txIds = new HashSet<ulong>();
            for (int i = 0; i < keys.Length; i++)
            {
                var entry = await client.Get((byte[])keys[i], 0UL);
                Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes(events[i].EventType)));
                txIds.Add(entry.Tx);
            }

            // Concurrent events are committed together: fewer transactions than events
            Assert.That(txIds.Count, Is.LessThan(events.Length));

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbBatchWriter_StopWhileWriting_CompletesEveryAcceptedWrite()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl)));
            var client = await provider.GetClientAsync(null);
            var writer = new ImmuDbBatchWriter(client, 16, 1);

            // Writes race with StopAsync: each one is either refused (ObjectDisposedException) or accepted and then committed
            var writes = Enumerable.Range(0, 200).Select(i => Task.Run(async () =>
            {
                try
                {
                    await writer.WriteAsync(Encoding.UTF8.GetBytes($"stop-{Guid.NewGuid()}"), Encoding.UTF8.GetBytes($"value{i}"));
                    return true;
                }
                catch (ObjectDisposedException)
                {
                    return false;
                }
            })).ToArray();
            var stop = Task.Run(() => writer.StopAsync());

            var all = Task.WhenAll(writes.Cast<Task>().Append(stop));
            var finished = await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(30)));
            Assert.That(finished, Is.SameAs(all), "a write was accepted but never completed");
            await all;

            Assert.ThrowsAsync<ObjectDisposedException>(() => writer.WriteAsync(new byte[] { 1 }, new byte[] { 1 }));

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbDataProvider_Batch_SameKeyFallsBackToSingleWrites()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            // The same key twice in one transaction is rejected by ImmuDB ("duplicated key"):
            // the batch must fall back to one write per event, and every caller must succeed
            var key = $"same-key-{Guid.NewGuid()}";
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => Encoding.UTF8.GetBytes(key))
                .ValueSelector(ev => Encoding.UTF8.GetBytes(ev.EventType))
                .ConcurrentBatches(1));

            var tasks = new Task<object>[32];
            for (int i = 0; i < tasks.Length; i++)
            {
                tasks[i] = provider.InsertEventAsync(new AuditEvent() { EventType = $"SameKey{i}" });
            }
            await Task.WhenAll(tasks);

            var client = await provider.GetClientAsync(null);
            var entry = await client.Get(key);
            Assert.That(Encoding.UTF8.GetString(entry.Value), Does.StartWith("SameKey"));

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbBatchWriter_BoundedQueueFull_WaitsForRoom()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl)));
            var client = await provider.GetClientAsync(null);
            var writer = new ImmuDbBatchWriter(client, 1, 1, 1);

            // One write per commit and room for one more in the queue: most of the burst waits for room, and every write is committed
            var keys = Enumerable.Range(0, 200).Select(i => Encoding.UTF8.GetBytes($"wait-{Guid.NewGuid()}")).ToArray();
            await Task.WhenAll(keys.Select((key, i) => Task.Run(() => writer.WriteAsync(key, Encoding.UTF8.GetBytes($"value{i}")))));
            await writer.StopAsync();

            for (var i = 0; i < keys.Length; i++)
            {
                var entry = await client.Get(keys[i], 0UL);
                Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes($"value{i}")));
            }

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbBatchWriter_BoundedQueueFull_CancelWhileWaiting()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl)));
            var client = await provider.GetClientAsync(null);
            var writer = new ImmuDbBatchWriter(client, 1, 1, 1);

            // Each write either is committed, or is cancelled while waiting for room and never written
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
            var keys = Enumerable.Range(0, 1000).Select(i => Encoding.UTF8.GetBytes($"cancel-{Guid.NewGuid()}")).ToArray();
            var writes = keys.Select(key => Task.Run(async () =>
            {
                try
                {
                    await writer.WriteAsync(key, key, cts.Token);
                    return true;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            })).ToArray();
            var committed = await Task.WhenAll(writes);
            await writer.StopAsync();

            Assert.That(committed, Does.Contain(true));
            Assert.That(committed, Does.Contain(false));
            for (var i = 0; i < keys.Length; i++)
            {
                if (committed[i])
                {
                    var entry = await client.Get(keys[i], 0UL);
                    Assert.That(entry.Value, Is.EqualTo(keys[i]));
                }
            }
            foreach (var i in Enumerable.Range(0, keys.Length).Where(i => !committed[i]).Take(20))
            {
                Assert.CatchAsync<Exception>(() => client.Get(keys[i], 0UL), "a cancelled write was stored");
            }

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbBatchWriter_SingleWriteFailureIsReturnedToCaller()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .MaxBatchSize(1)
                .KeySelector(_ => new byte[1025]));

            Assert.CatchAsync<Exception>(() => provider.InsertEventAsync(new AuditEvent()));

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbBatchWriter_FallbackReportsEachEntryFailure()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseUnverified)
                .Username(UsernameUnverified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .MaxBatchSize(32)
                .ConcurrentBatches(1)
                .KeySelector(ev => ev.EventType.StartsWith("Invalid") ? new byte[1025] : Encoding.UTF8.GetBytes(Guid.NewGuid().ToString()))
                .ValueSelector(ev => ev.EventType));

            var writes = Enumerable.Range(0, 128).Select(async i =>
            {
                try
                {
                    await provider.InsertEventAsync(new AuditEvent { EventType = i % 2 == 0 ? $"Invalid{i}" : $"Valid{i}" });
                    return true;
                }
                catch
                {
                    return false;
                }
            }).ToArray();

            var results = await Task.WhenAll(writes);
            Assert.That(results.Count(result => result), Is.EqualTo(64));
            Assert.That(results.Count(result => !result), Is.EqualTo(64));

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public async Task TestImmuDbDataProvider_MixedVerifiedAndExpiringWrites()
        {
            await ImmuDbDataProvider.ResetClientCacheAsync();
            // Verified writes (one at a time) and expiring writes (ConcurrentBatches slots) on the same client at the same time
            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseVerified)
                .Username(UsernameVerified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .UseVerifiedMethods()
                .ValueSelector(ev => Encoding.UTF8.GetBytes(ev.EventType))
                .ExpirationTimeout(ev => ev.EventType.EndsWith("0") ? (TimeSpan?)TimeSpan.FromMinutes(10) : null));

            var events = new AuditEvent[64];
            var tasks = new Task<object>[events.Length];
            for (int i = 0; i < events.Length; i++)
            {
                events[i] = new AuditEvent() { EventType = $"Mixed{i}{i % 2}" };
                tasks[i] = provider.InsertEventAsync(events[i]);
            }
            var keys = await Task.WhenAll(tasks);

            var client = await provider.GetClientAsync(null);
            for (int i = 0; i < keys.Length; i++)
            {
                var entry = await client.VerifiedGet((byte[])keys[i]);
                Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes(events[i].EventType)));
            }

            await ImmuDbDataProvider.ResetClientCacheAsync();
        }

        [Test]
        public void TestImmuDbDataProvider_Expiration()
        {
            // Arrange
            var key = "key_1";
            var value = "TestEvent_1";

            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseVerified)
                .Username(UsernameVerified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => key)
                .ValueSelector(ev => ev.EventType)
                .UseVerifiedMethods(true)
                .ExpirationTimeout(TimeSpan.FromSeconds(3)));

            // Act
            var scope = AuditScope.Create(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnEnd,
                EventType = value
            });

            var client = provider.GetClientAsync(scope.Event).GetAwaiter().GetResult();

            scope.Dispose();

            var eventId = (byte[])scope.EventId;

            var entry = client.VerifiedGet(eventId!).GetAwaiter().GetResult();

            Thread.Sleep(3000);

            Assert.ThrowsAsync<KeyNotFoundException>(async () =>
            {
                await client.VerifiedGet(eventId);
            });

            // Assert
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Key, Is.EqualTo(key));
            Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes(value)));
        }

        [Test]
        public async Task TestImmuDbDataProvider_ExpirationAsync()
        {
            // Arrange
            var key = "key_1";
            var value = "TestEvent_1";

            var provider = new ImmuDbDataProvider(c => c
                .Database(DatabaseVerified)
                .Username(UsernameVerified)
                .Password(Password)
                .ClientBuilder(b => b.WithServerUrl(ServerUrl))
                .KeySelector(_ => key)
                .ValueSelector(ev => ev.EventType)
                .UseVerifiedMethods(true)
                .ExpirationTimeout(TimeSpan.FromSeconds(3)));
            
            // Act
            var scope = await AuditScope.CreateAsync(new AuditScopeOptions()
            {
                DataProvider = provider,
                CreationPolicy = EventCreationPolicy.InsertOnEnd,
                EventType = value
            });
            
            var client = await provider.GetClientAsync(scope.Event);

            await scope.DisposeAsync();

            var eventId = (byte[])scope.EventId;
            
            var entry = await client.VerifiedGet(eventId!);

            await Task.Delay(3000);
            
            Assert.ThrowsAsync<KeyNotFoundException>(async () =>
            {
                await client.VerifiedGet(eventId);
            });

            // Assert
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Key, Is.EqualTo(key));
            Assert.That(entry.Value, Is.EqualTo(Encoding.UTF8.GetBytes(value)));
        }
    }
}

using System;
using System.Threading.Tasks;
using Audit.Core;
using Audit.Core.ConfigurationApi;
using Audit.ImmuDB.Providers;
using Moq;
using NUnit.Framework;

namespace Audit.ImmuDB.UnitTest
{
    [TestFixture]
    public class ImmuDbDataProviderConfigurationTests
    {
        [Test]
        public void ImmuDbDataProvider_Settings_FluentApi()
        {
            var dp = new ImmuDbDataProvider(c => c
                .Database("database")
                .Username("username")
                .Password("password")
                .ClientBuilder(b => b.WithServerUrl("server"))
                .KeySelector(_ => "key")
                .ValueSelector(_ => "value")
                .UseVerifiedMethods()
                .MaxBatchSize(64)
                .ConcurrentBatches(4)
                .BoundedQueueCapacity(128));

            Assert.That(dp.DatabaseName.GetValue(null), Is.EqualTo("database"));
            Assert.That(dp.Username.GetValue(null), Is.EqualTo("username"));
            Assert.That(dp.Password.GetValue(null), Is.EqualTo("password"));
            Assert.That(dp.KeySelector(new AuditEvent()), Is.EqualTo("key"));
            Assert.That(dp.ValueSelector(new AuditEvent()), Is.EqualTo("value"));
            Assert.That(dp.ClientBuilderAction, Is.Not.Null);
            Assert.That(dp.UseVerifiedMethods, Is.True);
            Assert.That(dp.MaxBatchSize, Is.EqualTo(64));
            Assert.That(dp.ConcurrentBatches, Is.EqualTo(4));
            Assert.That(dp.BoundedQueueCapacity, Is.EqualTo(128));
        }

        [Test]
        public void ImmuDbDataProvider_Batching_Defaults()
        {
            var dp = new ImmuDbDataProvider(c => c.Database("database"));

            Assert.That(dp.MaxBatchSize, Is.EqualTo(ImmuDbDataProvider.DefaultMaxBatchSize));
            Assert.That(dp.ConcurrentBatches, Is.EqualTo(ImmuDbDataProvider.DefaultConcurrentBatches));
            Assert.That(dp.BoundedQueueCapacity, Is.Null);
        }

        [Test]
        public void ImmuDbDataProvider_Batching_MustBePositive()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImmuDbDataProvider(c => c.MaxBatchSize(0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImmuDbDataProvider(c => c.ConcurrentBatches(0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImmuDbDataProvider { MaxBatchSize = 0 });
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImmuDbDataProvider { ConcurrentBatches = -1 });
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImmuDbDataProvider { BoundedQueueCapacity = 0 });
            Assert.Throws<ArgumentOutOfRangeException>(() => new ImmuDbDataProvider(c => c.BoundedQueueCapacity(0)));
        }

        [Test]
        public async Task ServerBusyRetry_RetriesOnlyTheConcurrencyLimitError()
        {
            var calls = 0;
            await ServerBusyRetry.RunAsync(() =>
            {
                calls++;
                return calls < 3 ? throw new InvalidOperationException("Status(StatusCode=\"Unknown\", Detail=\"max concurrency limit exceeded\")") : Task.CompletedTask;
            });
            Assert.That(calls, Is.EqualTo(3));

            calls = 0;
            Assert.ThrowsAsync<InvalidOperationException>(() => ServerBusyRetry.RunAsync(() =>
            {
                calls++;
                throw new InvalidOperationException("duplicated key");
            }));
            Assert.That(calls, Is.EqualTo(1), "Other errors are not retried");

            calls = 0;
            Assert.ThrowsAsync<InvalidOperationException>(() => ServerBusyRetry.RunAsync(() =>
            {
                calls++;
                throw new InvalidOperationException("max concurrency limit exceeded");
            }));
            Assert.That(calls, Is.EqualTo(10), "Gives up after 10 attempts");
        }

        [Test]
        public void ImmuDbDataProvider_ProcessExitIgnoresCleanupFailures()
        {
            Assert.DoesNotThrow(() => ImmuDbDataProvider.IgnoreCleanupFailure(() => throw new InvalidOperationException()));
        }

        [Test]
        public void UseImmuDb_SetsDataProvider()
        {
            var mockConfigurator = new Mock<IConfigurator>(MockBehavior.Loose);
            
            var result = mockConfigurator.Object.UseImmuDb(cfg => cfg.Database("Test"));

            Assert.That(result, Is.InstanceOf<ICreationPolicyConfigurator>());
            Assert.That(Configuration.DataProvider, Is.TypeOf<ImmuDbDataProvider>());
        }
    }
}
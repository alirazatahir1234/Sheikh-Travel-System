using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;
using Xunit;

namespace SheikhTravelSystem.Tests.GuardianAi;

public sealed class GuardianWave5Tests
{
    [Fact]
    public async Task EventBus_PublishesAndReadsEnvelope_AndTracksDeadLetters()
    {
        var opts = new StaticOptionsMonitor<GuardianEventBusOptions>(new GuardianEventBusOptions
        {
            Provider = "InProcess",
            AsyncDecouplingEnabled = true
        });
        var bus = new GuardianEventBus(new StubHttpClientFactory(), opts, NullLogger<GuardianEventBus>.Instance);

        var env = new GuardianBusEnvelope(
            MessageId: "msg-1",
            TenantId: 1,
            VehicleId: 42,
            Kind: "GpsAlert",
            EventType: "power_cut",
            Latitude: 31.5204,
            Longitude: 74.3587,
            Speed: 0m,
            Message: "Power cut",
            OccurredAtUtc: DateTime.UtcNow);

        await bus.PublishAsync(env);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        GuardianBusEnvelope? received = null;
        await foreach (var item in bus.ReadAllAsync(cts.Token))
        {
            received = item;
            bus.RecordProcessed();
            break;
        }

        Assert.NotNull(received);
        Assert.Equal("msg-1", received!.MessageId);

        bus.RecordDeadLetter(env, "Simulated error");
        var status = bus.GetStatus();
        Assert.Equal("InProcessChannel", status.ActiveProvider);
        Assert.Equal(1, status.PublishedCount);
        Assert.Equal(1, status.ProcessedCount);
        Assert.Equal(1, status.DeadLetterCount);
        Assert.Single(bus.GetDeadLetters());
    }

    [Fact]
    public void BehaviorBaselineEngine_TrainsAndDetectsUnusualHour_SpeedSpike_AndOvernightParking()
    {
        var samples = new List<VehiclePositionSample>();
        var baseDay = new DateTime(2026, 11, 1, 9, 0, 0);

        // 40 daytime driving samples (09:00–17:00) at 40–60 km/h + 15 parked samples at home (31.5204, 74.3587)
        for (var i = 0; i < 40; i++)
        {
            var hour = 9 + (i % 8);
            var day = baseDay.AddDays(i / 8).Date.AddHours(hour).AddMinutes(i % 60);
            samples.Add(new VehiclePositionSample(31.5204 + (i * 0.001), 74.3587, 45m + (i % 15), day));
        }
        for (var i = 0; i < 15; i++)
        {
            var night = baseDay.AddDays(i % 5).Date.AddHours(23).AddMinutes(i);
            samples.Add(new VehiclePositionSample(31.5204, 74.3587, 0m, night));
        }

        var baseline = GuardianBehaviorBaselineEngine.Train(1, 7, "Hilux", "LEA-101", samples, DateTime.UtcNow);
        Assert.True(baseline.IsMature);
        Assert.NotNull(baseline.UsualParkLatitude);

        // Normal daytime driving → normal
        var normal = GuardianBehaviorBaselineEngine.Evaluate(baseline, 31.53, 74.36, 52m, localHour: 11);
        Assert.False(normal.IsAnomaly);

        // Driving at 03:00 AM → unusual hour anomaly
        var unusualHour = GuardianBehaviorBaselineEngine.Evaluate(baseline, 31.53, 74.36, 45m, localHour: 3);
        Assert.True(unusualHour.IsAnomaly);
        Assert.Equal("behavior_unusual_hour", unusualHour.AnomalyCode);

        // Speed spike at 145 km/h → speed z-score anomaly
        var speedSpike = GuardianBehaviorBaselineEngine.Evaluate(baseline, 31.53, 74.36, 145m, localHour: 12);
        Assert.True(speedSpike.IsAnomaly);
        Assert.Equal("behavior_speed_spike", speedSpike.AnomalyCode);

        // Parked at 02:00 AM ~15 km away from usual home parking → unusual parking anomaly
        var unusualPark = GuardianBehaviorBaselineEngine.Evaluate(baseline, 31.66, 74.36, 0m, localHour: 2);
        Assert.True(unusualPark.IsAnomaly);
        Assert.Equal("behavior_unusual_parking", unusualPark.AnomalyCode);
    }

    [Fact]
    public void DualTrackerEvaluator_DetectsJamming_Failover_PrimaryRestored_AndBackupOffline()
    {
        var now = new DateTime(2026, 12, 10, 4, 0, 0, DateTimeKind.Utc);

        // Primary silent 10 min, backup fresh and moving at 42 km/h → JammingSuspected
        var jamming = GuardianDualTrackerEvaluator.Evaluate(
            GuardianDualTrackerEvaluator.StateStandby,
            primaryLastSeenUtc: now.AddMinutes(-10),
            backupLastHeartbeatUtc: now.AddSeconds(-20),
            backupSpeedKmh: 42m,
            previousBackupLat: 31.5204, previousBackupLng: 74.3587,
            currentBackupLat: 31.5250, currentBackupLng: 74.3587,
            failoverThresholdMinutes: 5,
            nowUtc: now);
        Assert.True(jamming.JammingSuspected);
        Assert.Equal(GuardianDualTrackerEvaluator.StateJammingSuspected, jamming.NextState);

        // Primary silent 10 min, backup fresh and stationary → FailoverActive (not jamming)
        var failover = GuardianDualTrackerEvaluator.Evaluate(
            GuardianDualTrackerEvaluator.StateStandby,
            primaryLastSeenUtc: now.AddMinutes(-10),
            backupLastHeartbeatUtc: now.AddSeconds(-20),
            backupSpeedKmh: 0m,
            previousBackupLat: 31.5204, previousBackupLng: 74.3587,
            currentBackupLat: 31.5204, currentBackupLng: 74.3587,
            failoverThresholdMinutes: 5,
            nowUtc: now);
        Assert.False(failover.JammingSuspected);
        Assert.True(failover.FailoverTriggered);
        Assert.Equal(GuardianDualTrackerEvaluator.StateFailoverActive, failover.NextState);

        // Primary restored while in JammingSuspected → Standby
        var restored = GuardianDualTrackerEvaluator.Evaluate(
            GuardianDualTrackerEvaluator.StateJammingSuspected,
            primaryLastSeenUtc: now.AddSeconds(-15),
            backupLastHeartbeatUtc: now.AddSeconds(-20),
            backupSpeedKmh: 0m,
            previousBackupLat: 31.5204, previousBackupLng: 74.3587,
            currentBackupLat: 31.5204, currentBackupLng: 74.3587,
            failoverThresholdMinutes: 5,
            nowUtc: now);
        Assert.True(restored.StateChanged);
        Assert.Equal(GuardianDualTrackerEvaluator.StateStandby, restored.NextState);

        // Primary healthy but backup silent > 24h → BackupOffline
        var backupDead = GuardianDualTrackerEvaluator.Evaluate(
            GuardianDualTrackerEvaluator.StateStandby,
            primaryLastSeenUtc: now.AddSeconds(-15),
            backupLastHeartbeatUtc: now.AddHours(-30),
            backupSpeedKmh: 0m,
            previousBackupLat: null, previousBackupLng: null,
            currentBackupLat: null, currentBackupLng: null,
            failoverThresholdMinutes: 5,
            nowUtc: now);
        Assert.Equal(GuardianDualTrackerEvaluator.StateBackupOffline, backupDead.NextState);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}

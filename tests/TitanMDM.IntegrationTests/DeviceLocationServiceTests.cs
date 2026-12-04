using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

using TitanMDM.Application.Automation;
using TitanMDM.Application.Location;
using TitanMDM.Domain.Entities;
using TitanMDM.Domain.Enums;
using TitanMDM.Infrastructure.Location;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.IntegrationTests;

public sealed class DeviceLocationServiceTests
{
    [Fact]
    public async Task HeartbeatRepitiendoLaUltimaPosicion_NoDuplicaFilas_YUnaNuevaSiSeGuarda()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        const string lastKnown =
            """
            { "latitude": 19.4326, "longitude": -99.1332, "accuracyMeters": 30,
              "source": "AndroidAgent-Heartbeat", "status": "OK",
              "capturedAtUtc": "2026-11-12T08:00:00Z" }
            """;

        // Equipo en interiores: el agente reenvía la misma posición.
        await service.ProcessLocationAsync(device.Id, lastKnown);
        await service.ProcessLocationAsync(device.Id, lastKnown);

        Assert.Single(db.DeviceLocations);
        Assert.Equal(
            DeviceCaptureState.Reported,
            Assert.Single(db.DeviceLocationStates).CaptureState);

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "latitude": 19.4330, "longitude": -99.1335, "accuracyMeters": 8,
              "source": "AndroidAgent-Heartbeat", "status": "OK",
              "capturedAtUtc": "2026-11-12T08:05:00Z" }
            """);

        Assert.Equal(2, db.DeviceLocations.Count());
    }

    [Fact]
    public async Task OnDemandReport_IsAlwaysPersisted_EvenWhenPolicyDisabled()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "latitude": -34.6037, "longitude": -58.3816,
              "accuracyMeters": 12.5, "source": "OnDemand",
              "capturedAtUtc": "2026-10-18T00:00:00Z" }
            """);

        var location = Assert.Single(db.DeviceLocations);
        Assert.Equal(device.Id, location.DeviceId);
        Assert.Equal(-34.6037, location.Latitude);

        var state = Assert.Single(db.DeviceLocationStates);
        Assert.Equal(DeviceCaptureState.Reported, state.CaptureState);
    }

    [Fact]
    public async Task ProactiveReport_IsIgnored_WhenPolicyMissingOrDisabled()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "latitude": -34.6037, "longitude": -58.3816,
              "source": "AndroidAgentProactive",
              "capturedAtUtc": "2026-10-18T00:00:00Z" }
            """);

        Assert.Empty(db.DeviceLocations);

        db.LocationReportingPolicies.Add(
            new LocationReportingPolicy(
                device.OrganizationId,
                isEnabled: false,
                reportingIntervalMinutes: 15,
                retentionDays: 30));
        await db.SaveChangesAsync();

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "latitude": -34.6037, "longitude": -58.3816,
              "source": "AndroidAgentProactive",
              "capturedAtUtc": "2026-10-18T00:00:00Z" }
            """);

        Assert.Empty(db.DeviceLocations);
    }

    [Fact]
    public async Task ProactiveReport_IsPersisted_WhenPolicyEnabled()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        db.LocationReportingPolicies.Add(
            new LocationReportingPolicy(
                device.OrganizationId,
                isEnabled: true,
                reportingIntervalMinutes: 15,
                retentionDays: 30));
        await db.SaveChangesAsync();
        var service = CreateService(db);

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "latitude": -34.6037, "longitude": -58.3816,
              "source": "AndroidAgentProactive",
              "capturedAtUtc": "2026-10-18T00:00:00Z" }
            """);

        Assert.Single(db.DeviceLocations);
    }

    [Fact]
    public async Task ManualEnrollmentHeartbeat_StoresCoordinates_WithoutPolicy()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "latitude": 19.4326, "longitude": -99.1332,
              "accuracyMeters": 12, "source": "AndroidAgent-Heartbeat",
              "status": "OK",
              "capturedAtUtc": "2026-11-12T08:00:00Z" }
            """);

        var location = Assert.Single(db.DeviceLocations);
        Assert.Equal(device.Id, location.DeviceId);
        Assert.Equal(19.4326, location.Latitude);
        Assert.Equal(-99.1332, location.Longitude);
        Assert.Equal("AndroidAgent-Heartbeat", location.Source);
        Assert.Equal(
            DeviceCaptureState.Reported,
            Assert.Single(db.DeviceLocationStates).CaptureState);
    }

    [Fact]
    public async Task FactoryEnrollmentProactiveWifiReport_ResolvesCoordinates()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        db.LocationReportingPolicies.Add(
            new LocationReportingPolicy(
                device.OrganizationId,
                isEnabled: true,
                reportingIntervalMinutes: 15,
                retentionDays: 30));
        await db.SaveChangesAsync();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Inventory:WifiAccessPoints:0:Bssid"] =
                        "AA:BB:CC:DD:EE:FF",
                    ["Inventory:WifiAccessPoints:0:Latitude"] =
                        "19.4326",
                    ["Inventory:WifiAccessPoints:0:Longitude"] =
                        "-99.1332",
                    ["Inventory:WifiAccessPoints:0:Label"] =
                        "Almacen central"
                })
            .Build();

        var service = CreateService(
            db,
            wifiAccessPoints:
                new WifiAccessPointDirectory(configuration));

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "source": "AndroidAgent-Proactive-WifiBssid",
              "status": "WIFI_ONLY",
              "bssid": "aa-bb-cc-dd-ee-ff",
              "rssi": -61 }
            """);

        var location = Assert.Single(db.DeviceLocations);
        Assert.Equal(19.4326, location.Latitude);
        Assert.Equal(-99.1332, location.Longitude);
        Assert.Equal(
            "AndroidAgent-Proactive-WifiBssid-WifiBssid",
            location.Source);
        Assert.Equal(
            DeviceCaptureState.Reported,
            Assert.Single(db.DeviceLocationStates).CaptureState);
    }

    [Fact]
    public async Task PermissionDeniedReport_RecordsCaptureState_WithoutInventingCoordinates()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var notifier = new StubNotifier();
        var service = CreateService(db, notifier);

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "status": "PERMISSION_DENIED", "source": "AndroidAgent" }
            """);

        Assert.Empty(db.DeviceLocations);

        var state = Assert.Single(db.DeviceLocationStates);
        Assert.Equal(DeviceCaptureState.PermissionDenied, state.CaptureState);

        var latest = await service.GetLatestAsync(
            device.OrganizationId,
            device.Id);
        Assert.Null(latest);

        Assert.Single(notifier.Calls);
    }

    [Theory]
    [InlineData("UNAVAILABLE", DeviceCaptureState.Unavailable)]
    [InlineData("DISABLED", DeviceCaptureState.DisabledByPolicy)]
    public async Task StatusOnlyReport_MapsExpectedCaptureState(
        string status,
        DeviceCaptureState expected)
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        await service.ProcessLocationAsync(
            device.Id,
            $$"""{ "status": "{{status}}" }""");

        var state = Assert.Single(db.DeviceLocationStates);
        Assert.Equal(expected, state.CaptureState);
        Assert.Empty(db.DeviceLocations);
    }

    [Fact]
    public async Task StatusOnlyReport_UpsertsExistingState_InsteadOfDuplicating()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        await service.ProcessLocationAsync(
            device.Id,
            """{ "status": "PERMISSION_DENIED" }""");
        await service.ProcessLocationAsync(
            device.Id,
            """{ "status": "UNAVAILABLE" }""");

        var state = Assert.Single(db.DeviceLocationStates);
        Assert.Equal(DeviceCaptureState.Unavailable, state.CaptureState);
    }

    [Fact]
    public async Task ProactiveStatusReport_IsRecorded_EvenWhenPolicyDisabled()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "status": "PERMISSION_DENIED",
              "source": "AndroidAgentProactive" }
            """);

        var state = Assert.Single(db.DeviceLocationStates);
        Assert.Equal(DeviceCaptureState.PermissionDenied, state.CaptureState);
    }

    [Fact]
    public async Task GetLatestAndHistory_AreIsolatedByOrganization()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "latitude": -34.6037, "longitude": -58.3816,
              "source": "OnDemand",
              "capturedAtUtc": "2026-10-18T00:00:00Z" }
            """);

        var foreignOrganizationId = Guid.NewGuid();

        Assert.Null(
            await service.GetLatestAsync(
                foreignOrganizationId,
                device.Id));

        Assert.Empty(
            await service.GetHistoryAsync(
                foreignOrganizationId,
                device.Id,
                10));
    }

    [Fact]
    public async Task GetHistory_RespectsClampedLimit()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        for (var i = 0; i < 3; i++)
        {
            db.DeviceLocations.Add(
                new DeviceLocation(
                    device.OrganizationId,
                    device.Id,
                    -34.6,
                    -58.3,
                    10,
                    null,
                    null,
                    "OnDemand",
                    DateTime.UtcNow.AddMinutes(-i)));
        }

        await db.SaveChangesAsync();

        var history = await service.GetHistoryAsync(
            device.OrganizationId,
            device.Id,
            limit: 0);

        Assert.Single(history);
    }

    [Fact]
    public async Task FleetLocations_ResolveFreshStaleNoLocationAndPermissionDenied()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();

        var fresh = await SeedDeviceAsync(
            db,
            organizationId,
            "Fresh device");
        var stale = await SeedDeviceAsync(
            db,
            organizationId,
            "Stale device");
        var withoutLocation = await SeedDeviceAsync(
            db,
            organizationId,
            "No location device");
        var denied = await SeedDeviceAsync(
            db,
            organizationId,
            "Denied device");

        db.DeviceLocations.Add(
            new DeviceLocation(
                organizationId,
                fresh.Id,
                -34.6,
                -58.3,
                10,
                null,
                null,
                "OnDemand",
                DateTime.UtcNow.AddMinutes(-2)));

        db.DeviceLocations.Add(
            new DeviceLocation(
                organizationId,
                stale.Id,
                -34.7,
                -58.4,
                10,
                null,
                null,
                "OnDemand",
                DateTime.UtcNow.AddHours(-3)));

        db.DeviceLocationStates.Add(
            new DeviceLocationState(
                organizationId,
                denied.Id,
                DeviceCaptureState.PermissionDenied,
                DateTime.UtcNow,
                "AndroidAgent"));

        await db.SaveChangesAsync();

        var service = CreateService(db);
        var fleet = await service.GetFleetLocationsAsync(
            organizationId,
            new FleetLocationFilters(
                Search: null,
                Manufacturer: null,
                Department: null,
                DeviceGroupId: null,
                SiteId: null,
                Status: null,
                LocationState: null,
                MaxSignalAgeMinutes: null));

        Assert.Equal(4, fleet.Count);
        Assert.Equal(
            "Fresh",
            fleet.Single(x => x.DeviceId == fresh.Id).LocationState);
        Assert.Equal(
            "Stale",
            fleet.Single(x => x.DeviceId == stale.Id).LocationState);
        Assert.Equal(
            "NoLocation",
            fleet.Single(x => x.DeviceId == withoutLocation.Id).LocationState);
        Assert.Equal(
            "PermissionDenied",
            fleet.Single(x => x.DeviceId == denied.Id).LocationState);
    }

    // ✅ Fix: "Sin ubicación" no distinguía un agente que nunca reportó de
    // uno que reporta sin poder obtener posición (GPS del sistema apagado o
    // sin señal en interiores).
    [Fact]
    public async Task FleetLocations_ReportedWithoutFix_IsNoFix_NotNoLocation()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();

        var noFix = await SeedDeviceAsync(db, organizationId, "CK65 sin senal");
        var neverReported = await SeedDeviceAsync(db, organizationId, "CK65 nueva");

        db.DeviceLocationStates.Add(
            new DeviceLocationState(
                organizationId,
                noFix.Id,
                DeviceCaptureState.Unavailable,
                DateTime.UtcNow,
                "AndroidAgent-Proactive-WifiBssid"));

        await db.SaveChangesAsync();

        var fleet = await CreateService(db).GetFleetLocationsAsync(
            organizationId,
            new FleetLocationFilters(null, null, null, null, null, null, null, null));

        Assert.Equal("NoFix", fleet.Single(x => x.DeviceId == noFix.Id).LocationState);
        Assert.Equal("NoLocation", fleet.Single(x => x.DeviceId == neverReported.Id).LocationState);

        var filtered = await CreateService(db).GetFleetLocationsAsync(
            organizationId,
            new FleetLocationFilters(null, null, null, null, null, null, "NoFix", null));

        Assert.Equal(noFix.Id, Assert.Single(filtered).DeviceId);
    }

    [Fact]
    public async Task FleetLocations_AreIsolatedByOrganization()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var device = await SeedDeviceAsync(
            db,
            organizationId,
            "Org device");

        db.DeviceLocations.Add(
            new DeviceLocation(
                organizationId,
                device.Id,
                -34.6,
                -58.3,
                10,
                null,
                null,
                "OnDemand",
                DateTime.UtcNow));
        await db.SaveChangesAsync();

        var service = CreateService(db);

        Assert.Empty(
            await service.GetFleetLocationsAsync(
                Guid.NewGuid(),
                EmptyFilters()));
        Assert.Single(
            await service.GetFleetLocationsAsync(
                organizationId,
                EmptyFilters()));
    }

    [Fact]
    public async Task FleetLocations_ExcludeNonAndroidDevices_FromMixedInventory()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var android = await SeedDeviceAsync(
            db,
            organizationId,
            "Android tablet",
            DevicePlatform.Android);
        var windows = await SeedDeviceAsync(
            db,
            organizationId,
            "Windows laptop",
            DevicePlatform.Windows);

        db.DeviceLocations.AddRange(
            new DeviceLocation(
                organizationId,
                android.Id,
                -34.6,
                -58.3,
                10,
                null,
                null,
                "AndroidAgent",
                DateTime.UtcNow),
            new DeviceLocation(
                organizationId,
                windows.Id,
                -34.7,
                -58.4,
                10,
                null,
                null,
                "WindowsAgent",
                DateTime.UtcNow));
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var fleet = await service.GetFleetLocationsAsync(
            organizationId,
            EmptyFilters());

        Assert.Equal(
            android.Id,
            Assert.Single(fleet).DeviceId);
        Assert.All(
            fleet,
            row => Assert.Equal("Android", row.Platform));
        Assert.DoesNotContain(
            fleet,
            row => row.DeviceId == windows.Id);
    }

    [Fact]
    public async Task FleetLocations_ApplySearchAndLocationStateFilters()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var matching = await SeedDeviceAsync(
            db,
            organizationId,
            "Tablet-Alfa");
        var other = await SeedDeviceAsync(
            db,
            organizationId,
            "Tablet-Beta");

        db.DeviceLocations.Add(
            new DeviceLocation(
                organizationId,
                matching.Id,
                -34.6,
                -58.3,
                10,
                null,
                null,
                "OnDemand",
                DateTime.UtcNow));

        db.DeviceLocations.Add(
            new DeviceLocation(
                organizationId,
                other.Id,
                -34.7,
                -58.4,
                10,
                null,
                null,
                "OnDemand",
                DateTime.UtcNow.AddDays(-5)));
        await db.SaveChangesAsync();

        var service = CreateService(db);

        var searched = await service.GetFleetLocationsAsync(
            organizationId,
            EmptyFilters() with { Search = "Alfa" });
        Assert.Equal(
            matching.Id,
            Assert.Single(searched).DeviceId);

        var staleOnly = await service.GetFleetLocationsAsync(
            organizationId,
            EmptyFilters() with
            {
                LocationState = "Stale",
                MaxSignalAgeMinutes = 10080
            });
        Assert.Equal(
            other.Id,
            Assert.Single(staleOnly).DeviceId);
    }

    [Fact]
    public async Task UpdateReportingPolicy_CreatesThenUpdatesSingleRow()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var service = CreateService(db);

        Assert.Null(
            await service.GetReportingPolicyAsync(organizationId));

        var created = await service.UpdateReportingPolicyAsync(
            organizationId,
            new UpdateReportingPolicyRequest(
                IsEnabled: true,
                ReportingIntervalMinutes: 10,
                RetentionDays: 15));
        Assert.True(created.IsEnabled);

        var updated = await service.UpdateReportingPolicyAsync(
            organizationId,
            new UpdateReportingPolicyRequest(
                IsEnabled: false,
                ReportingIntervalMinutes: 20,
                RetentionDays: 45));

        var policy = Assert.Single(db.LocationReportingPolicies);
        Assert.Equal(policy.Id, updated.Id);
        Assert.False(policy.IsEnabled);
        Assert.Equal(20, policy.ReportingIntervalMinutes);
        Assert.Equal(45, policy.RetentionDays);
    }

    [Fact]
    public async Task PurgeOldLocations_RemovesOnlyPastRetentionWindow()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var service = CreateService(db);

        await service.UpdateReportingPolicyAsync(
            organizationId,
            new UpdateReportingPolicyRequest(
                IsEnabled: true,
                ReportingIntervalMinutes: 15,
                RetentionDays: 30));

        var recent = new DeviceLocation(
            organizationId,
            Guid.NewGuid(),
            -34.6,
            -58.3,
            10,
            null,
            null,
            "OnDemand",
            DateTime.UtcNow.AddDays(-5));

        var ancient = new DeviceLocation(
            organizationId,
            Guid.NewGuid(),
            -34.7,
            -58.4,
            10,
            null,
            null,
            "OnDemand",
            DateTime.UtcNow.AddDays(-60));

        db.DeviceLocations.AddRange(recent, ancient);
        await db.SaveChangesAsync();

        await service.PurgeOldLocationsAsync(organizationId);

        var remaining = Assert.Single(db.DeviceLocations);
        Assert.Equal(recent.Id, remaining.Id);
    }

    [Fact]
    public async Task PurgeOldLocations_IsSkipped_WhenPolicyDisabled()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var service = CreateService(db);

        var ancient = new DeviceLocation(
            organizationId,
            Guid.NewGuid(),
            -34.7,
            -58.4,
            10,
            null,
            null,
            "OnDemand",
            DateTime.UtcNow.AddDays(-400));

        db.DeviceLocations.Add(ancient);
        await db.SaveChangesAsync();

        await service.PurgeOldLocationsAsync(organizationId);

        Assert.Single(db.DeviceLocations);
    }

    [Fact]
    public async Task OfflineDeviceWithoutLocation_ResolvesNoLocation_BeforeOffline()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        device.MarkOffline();
        var service = CreateService(db);

        var fleet = await service.GetFleetLocationsAsync(
            device.OrganizationId,
            EmptyFilters());

        var row = fleet.Single(x => x.DeviceId == device.Id);
        Assert.Equal("NoLocation", row.LocationState);
        Assert.Null(row.Latitude);
        Assert.Null(row.Longitude);
        Assert.Null(row.SignalAgeMinutes);
    }

    [Fact]
    public async Task OfflineDevice_WithOldLocation_ResolvesOffline()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        device.MarkOffline();

        db.DeviceLocations.Add(
            new DeviceLocation(
                device.OrganizationId,
                device.Id,
                -34.6,
                -58.3,
                10,
                null,
                null,
                "OnDemand",
                DateTime.UtcNow));
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var fleet = await service.GetFleetLocationsAsync(
            device.OrganizationId,
            EmptyFilters());

        Assert.Equal(
            "Offline",
            fleet.Single(x => x.DeviceId == device.Id).LocationState);
    }

    [Fact]
    public async Task GeofenceEnter_DispatchesAutomationEvent()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var automation = new StubDispatcher();
        var service = CreateService(db, automation: automation);

        var geofence = new Geofence(
            device.OrganizationId,
            "Casa central",
            null,
            -34.6037,
            -58.3816,
            500,
            alertOnEnter: true,
            alertOnExit: true);
        db.Geofences.Add(geofence);

        db.GeofenceDeviceAssignments.Add(
            new GeofenceDeviceAssignment(
                device.OrganizationId,
                geofence.Id,
                device.Id));
        await db.SaveChangesAsync();

        await service.ProcessLocationAsync(
            device.Id,
            """
            { "latitude": -34.6038, "longitude": -58.3817,
              "source": "OnDemand",
              "capturedAtUtc": "2026-10-18T00:00:00Z" }
            """);

        var triggered = Assert.Single(automation.Triggers);
        Assert.Equal("GeofenceEnter", triggered);
        Assert.Single(db.GeofenceEvents);
        Assert.Single(db.GeofenceDeviceStates);
    }

    [Fact]
    public async Task InvalidCoordinates_AreRejected_WithoutPersisting()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var service = CreateService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ProcessLocationAsync(
                device.Id,
                """{ "latitude": 120.0, "longitude": 0.0 }"""));

        Assert.Empty(db.DeviceLocations);
        Assert.Empty(db.DeviceLocationStates);
    }

    [Fact]
    public async Task UnknownDevice_IsRejected()
    {
        await using var db = Open();
        var service = CreateService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ProcessLocationAsync(
                Guid.NewGuid(),
                """{ "latitude": 0.0, "longitude": 0.0 }"""));
    }

    [Fact]
    public async Task CreateGeofence_PersistsCenterRadiusAndAlerts()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var service = CreateService(db);

        var created = await service.CreateGeofenceAsync(
            organizationId,
            new CreateGeofenceRequest(
                "Oficina principal",
                "Sede corporativa",
                Latitude: 18.4861,
                Longitude: -69.9312,
                RadiusMeters: 350,
                AlertOnEnter: true,
                AlertOnExit: false));

        var geofence = Assert.Single(db.Geofences);
        Assert.Equal(created.Id, geofence.Id);
        Assert.Equal(organizationId, geofence.OrganizationId);
        Assert.Equal(18.4861, geofence.Latitude);
        Assert.Equal(-69.9312, geofence.Longitude);
        Assert.Equal(350, geofence.RadiusMeters);
        Assert.True(geofence.AlertOnEnter);
        Assert.False(geofence.AlertOnExit);
        Assert.Equal(0, created.AssignedDevices);
    }

    [Fact]
    public async Task AssignDevices_AcceptsAndroidDeviceFromOrganization()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var device = await SeedDeviceAsync(
            db,
            organizationId,
            "Android tablet",
            DevicePlatform.Android);
        var geofence = await SeedGeofenceAsync(db, organizationId);
        var service = CreateService(db);

        await service.AssignDevicesAsync(
            organizationId,
            geofence.Id,
            [device.Id]);

        var assignment = Assert.Single(db.GeofenceDeviceAssignments);
        Assert.Equal(device.Id, assignment.DeviceId);
        Assert.Equal(geofence.Id, assignment.GeofenceId);
        Assert.Equal(organizationId, assignment.OrganizationId);
    }

    [Fact]
    public async Task AssignDevices_RejectsWindowsDevice()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var windows = await SeedDeviceAsync(
            db,
            organizationId,
            "Windows laptop",
            DevicePlatform.Windows);
        var geofence = await SeedGeofenceAsync(db, organizationId);
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AssignDevicesAsync(
                organizationId,
                geofence.Id,
                [windows.Id]));

        Assert.Contains("Android", exception.Message);
        Assert.Empty(db.GeofenceDeviceAssignments);
    }

    [Fact]
    public async Task AssignDevices_RejectsDeviceFromAnotherOrganization()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var foreign = await SeedDeviceAsync(
            db,
            Guid.NewGuid(),
            "Foreign Android",
            DevicePlatform.Android);
        var geofence = await SeedGeofenceAsync(db, organizationId);
        var service = CreateService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AssignDevicesAsync(
                organizationId,
                geofence.Id,
                [foreign.Id]));

        Assert.Empty(db.GeofenceDeviceAssignments);
    }

    [Fact]
    public async Task AssignDevices_RejectsWholeRequest_WhenAnyDeviceIsInvalid()
    {
        await using var db = Open();
        var organizationId = Guid.NewGuid();
        var android = await SeedDeviceAsync(
            db,
            organizationId,
            "Android tablet",
            DevicePlatform.Android);
        var windows = await SeedDeviceAsync(
            db,
            organizationId,
            "Windows laptop",
            DevicePlatform.Windows);
        var geofence = await SeedGeofenceAsync(db, organizationId);
        var service = CreateService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AssignDevicesAsync(
                organizationId,
                geofence.Id,
                [android.Id, windows.Id]));

        Assert.Empty(db.GeofenceDeviceAssignments);
    }

    private static async Task<Geofence> SeedGeofenceAsync(
        TitanMdmDbContext db,
        Guid organizationId)
    {
        var geofence = new Geofence(
            organizationId,
            "Zona de prueba",
            null,
            18.4861,
            -69.9312,
            250,
            alertOnEnter: true,
            alertOnExit: true);

        db.Geofences.Add(geofence);
        await db.SaveChangesAsync();
        return geofence;
    }

    private static DeviceLocationService CreateService(
        TitanMdmDbContext db,
        StubNotifier? notifier = null,
        StubDispatcher? automation = null,
        WifiAccessPointDirectory? wifiAccessPoints = null)
    {
        return new DeviceLocationService(
            db,
            automation ?? new StubDispatcher(),
            notifier,
            wifiAccessPoints);
    }

    private static FleetLocationFilters EmptyFilters()
    {
        return new FleetLocationFilters(
            Search: null,
            Manufacturer: null,
            Department: null,
            DeviceGroupId: null,
            SiteId: null,
            Status: null,
            LocationState: null,
            MaxSignalAgeMinutes: null);
    }

    private static TitanMdmDbContext Open()
    {
        var options = new DbContextOptionsBuilder<TitanMdmDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new TitanMdmDbContext(options);
    }

    private static async Task<Device> SeedDeviceAsync(
        TitanMdmDbContext db,
        Guid? organizationId = null,
        string deviceName = "Test device",
        DevicePlatform platform = DevicePlatform.Android)
    {
        var device = new Device(
            organizationId ?? Guid.NewGuid(),
            deviceName,
            platform,
            Guid.NewGuid().ToString("N"));
        db.Devices.Add(device);
        await db.SaveChangesAsync();
        return device;
    }

    private sealed class StubDispatcher
        : IAutomationEventDispatcher
    {
        public List<string> Triggers { get; } = [];

        public Task DispatchAsync(
            Guid organizationId,
            Guid? deviceId,
            string triggerType,
            object? payload = null,
            Guid? actorUserId = null,
            CancellationToken cancellationToken = default)
        {
            Triggers.Add(triggerType);
            return Task.CompletedTask;
        }
    }

    private sealed class StubNotifier
        : ILocationUpdateNotifier
    {
        public List<(Guid OrganizationId, Guid DeviceId, string LocationState)>
            Calls
        {
            get;
        } = [];

        public Task NotifyLocationUpdatedAsync(
            Guid organizationId,
            Guid deviceId,
            string locationState,
            DateTime? capturedAtUtc,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((organizationId, deviceId, locationState));
            return Task.CompletedTask;
        }
    }
}

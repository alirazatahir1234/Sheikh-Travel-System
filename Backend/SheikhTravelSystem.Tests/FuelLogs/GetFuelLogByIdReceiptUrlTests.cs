using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.FuelLogs.DTOs;
using SheikhTravelSystem.Application.Features.FuelLogs.Queries;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Tests.FuelLogs;

public class GetFuelLogByIdReceiptUrlTests
{
    [Theory]
    [InlineData("fuel/receipt.jpg", "https://files.example/fuel/receipt.jpg")]
    [InlineData(null, null)]
    public async Task Receipt_storage_key_is_returned_as_a_readable_url(string? stored, string? expected)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(7);
        var files = new Mock<IFileStorageService>();
        files.Setup(f => f.ResolveReadUrl("fuel/receipt.jpg")).Returns("https://files.example/fuel/receipt.jpg");
        var repo = new Mock<IFuelLogRepository>();
        repo.Setup(r => r.GetByIdAsync(3, 7, It.IsAny<CancellationToken>())).ReturnsAsync(new FuelLogDto(
            3, 1, null, 10, 1, 10, 100, FuelType.Diesel, DateTime.UtcNow, null, DateTime.UtcNow, stored));

        var result = await new GetFuelLogByIdQueryHandler(repo.Object, tenant.Object, files.Object)
            .Handle(new GetFuelLogByIdQuery(3), CancellationToken.None);

        result.Data!.ReceiptUrl.Should().Be(expected);
    }
}

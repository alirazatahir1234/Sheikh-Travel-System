using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SheikhTravelSystem.API.Controllers;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;
using SheikhTravelSystem.Application.Features.DriverApp.DTOs;
using Xunit;

namespace SheikhTravelSystem.Tests.DriverApp;

/// <summary>
/// Which company code reaches the driver login and forgot-password handlers: the body's code,
/// else the X-Tenant-Slug header. Older app builds send "default" in the header on every request,
/// so that header means "no company named"; a typed code of "default" is Sheikh Travel's real slug.
/// </summary>
public class DriverAppControllerCompanyCodeTests
{
    private readonly Mock<ISender> _sender = new();
    private DriverLoginCommand? _login;
    private DriverForgotPasswordCommand? _forgot;

    public DriverAppControllerCompanyCodeTests()
    {
        _sender.Setup(s => s.Send(It.IsAny<DriverLoginCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ApiResponse<DriverAuthResultDto>>, CancellationToken>((c, _) => _login = (DriverLoginCommand)c)
            .ReturnsAsync(ApiResponse<DriverAuthResultDto>.FailResponse("x"));
        _sender.Setup(s => s.Send(It.IsAny<DriverForgotPasswordCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ApiResponse<object>>, CancellationToken>((c, _) => _forgot = (DriverForgotPasswordCommand)c)
            .ReturnsAsync(ApiResponse<object>.SuccessResponse(new { }));
    }

    private DriverAppController Controller(string? slugHeader)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(_sender.Object).BuildServiceProvider(),
        };
        if (slugHeader is not null) context.Request.Headers["X-Tenant-Slug"] = slugHeader;
        return new DriverAppController { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(null, "default", null)]
    [InlineData(null, " Default ", null)]
    [InlineData(null, "acme", "acme")]
    [InlineData(" beta ", "acme", "beta")]
    [InlineData("default", null, "default")]
    [InlineData("default", "acme", "default")]
    [InlineData("  ", "acme", "acme")]
    public async Task Login_takes_the_body_code_else_a_non_default_header(string? body, string? header, string? expected)
    {
        await Controller(header).Login(new DriverLoginRequest("03001234567", "pw", body));

        _login!.CompanyCode.Should().Be(expected);
    }

    [Theory]
    [InlineData(null, "default", null)]
    [InlineData("default", null, "default")]
    [InlineData(null, "acme", "acme")]
    public async Task Forgot_password_uses_the_same_rule(string? body, string? header, string? expected)
    {
        await Controller(header).ForgotPassword(new DriverForgotPasswordRequest("03001234567", body));

        _forgot!.CompanyCode.Should().Be(expected);
    }
}

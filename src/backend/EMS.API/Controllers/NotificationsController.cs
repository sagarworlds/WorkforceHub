using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMS.API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class NotificationsController : ControllerBase
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IRealtimeNotificationService _notifications;
        private readonly IEmployeeService _employeeService;
        private readonly ICurrentUserService _currentUser;

        public NotificationsController(
            IRealtimeNotificationService notifications,
            IEmployeeService employeeService,
            ICurrentUserService currentUser)
        {
            _notifications = notifications;
            _employeeService = employeeService;
            _currentUser = currentUser;
        }

        [HttpGet("recent")]
        public async Task<IActionResult> GetRecent()
        {
            if (!_currentUser.UserId.HasValue)
                return Unauthorized();

            var self = await _employeeService.GetByUserIdAsync(_currentUser.UserId.Value);
            var role = _currentUser.Role ?? "Employee";
            return Ok(_notifications.GetRecent(
                _currentUser.UserId.Value,
                role,
                self?.DepartmentId,
                organizationId: _currentUser.OrganizationId));
        }

        [HttpGet("stream")]
        public async Task Stream(CancellationToken cancellationToken)
        {
            if (!_currentUser.UserId.HasValue)
            {
                Response.StatusCode = 401;
                return;
            }

            var self = await _employeeService.GetByUserIdAsync(_currentUser.UserId.Value);
            var role = _currentUser.Role ?? "Employee";

            Response.Headers.ContentType = "text/event-stream";
            Response.Headers.CacheControl = "no-cache";
            Response.Headers["X-Accel-Buffering"] = "no";

            await Response.WriteAsync("event: connected\ndata: {}\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);

            using var subscription = _notifications.Subscribe(
                _currentUser.UserId.Value,
                role,
                self?.DepartmentId,
                _currentUser.OrganizationId);

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    using var heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    heartbeatCts.CancelAfter(TimeSpan.FromSeconds(25));

                    try
                    {
                        if (await subscription.Reader.WaitToReadAsync(heartbeatCts.Token))
                        {
                            while (subscription.Reader.TryRead(out var item))
                            {
                                var json = JsonSerializer.Serialize(item, JsonOptions);
                                await Response.WriteAsync($"event: notification\ndata: {json}\n\n", cancellationToken);
                            }
                            await Response.Body.FlushAsync(cancellationToken);
                        }
                        else
                        {
                            break;
                        }
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        await Response.WriteAsync(": keepalive\n\n", cancellationToken);
                        await Response.Body.FlushAsync(cancellationToken);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Client disconnected cleanly
            }
        }
    }
}

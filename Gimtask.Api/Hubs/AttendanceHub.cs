using Microsoft.AspNetCore.SignalR;

namespace Gimtask.Api.Hubs
{
    public class AttendanceHub : Hub
    {
        // Clients will connect to this Hub. 
        // We don't need server-side methods right now because the API controller will push data directly to clients.
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.WhatsApp.Automation;
using SheikhTravelSystem.Application.Features.WhatsApp.Commands;
using SheikhTravelSystem.Application.Features.WhatsApp.DTOs;

namespace SheikhTravelSystem.API.Controllers;

[Authorize]
[Route("api/whatsapp")]
public class WhatsAppAutomationController : BaseApiController
{
    [HttpGet("automation-rules")]
    [RequirePermission(WhatsAppPermissions.Manage)]
    public async Task<IActionResult> GetRules()
        => Ok(await Mediator.Send(new GetWhatsAppAutomationRulesQuery()));

    [HttpPut("automation-rules/{eventType}")]
    [RequirePermission(WhatsAppPermissions.Manage)]
    public async Task<IActionResult> UpsertRule(string eventType, [FromBody] UpsertAutomationRuleRequest body)
    {
        var result = await Mediator.Send(new UpsertWhatsAppAutomationRuleCommand(
            eventType,
            body.IsEnabled,
            body.AccountId,
            body.TemplateName,
            body.OffsetMinutes,
            body.NotifyBooker,
            body.IsUrgent));
        if (!result.Success && string.Equals(result.Code, "TEMPLATE_NOT_APPROVED", StringComparison.Ordinal))
            return Conflict(result);
        return Ok(result);
    }

    [HttpGet("automation-rules/{eventType}/preview")]
    [RequirePermission(WhatsAppPermissions.Manage)]
    public async Task<IActionResult> Preview(string eventType, [FromQuery] int bookingId)
        => Ok(await Mediator.Send(new PreviewWhatsAppAutomationQuery(eventType, bookingId)));

    [HttpPost("automation-events/{id:long}/resend")]
    [RequirePermission(WhatsAppPermissions.Reply)]
    public async Task<IActionResult> Resend(long id)
    {
        var result = await Mediator.Send(new ResendWhatsAppAutomationEventCommand(id));
        if (!result.Success)
            return BadRequest(result);
        return Accepted(result);
    }

    [HttpPost("consents")]
    [RequirePermission(WhatsAppPermissions.Reply)]
    public async Task<IActionResult> RecordConsent([FromBody] RecordConsentRequest body)
        => Ok(await Mediator.Send(new RecordWhatsAppConsentCommand(body.WaId ?? "", body.Note)));

    [HttpDelete("consents/{waId}")]
    [RequirePermission(WhatsAppPermissions.Reply)]
    public async Task<IActionResult> OptOut(string waId)
        => Ok(await Mediator.Send(new OptOutWhatsAppConsentCommand(waId)));
}

[Authorize]
[RequireProduct(TenantModuleCatalog.BookingsModuleCode, LogFirst = true)]
[Route("api/bookings")]
public class BookingWhatsAppTimelineController : BaseApiController
{
    [HttpGet("{bookingId:int}/whatsapp-timeline")]
    [RequirePermission(WhatsAppPermissions.View)]
    public async Task<IActionResult> Timeline(int bookingId)
        => Ok(await Mediator.Send(new GetBookingWhatsAppTimelineQuery(bookingId)));
}

[AllowAnonymous]
[ApiController]
[Route("api/public/tracking")]
[EnableRateLimiting("public")]
public class PublicTrackingController(ILogger<PublicTrackingController> logger) : BaseApiController
{
    [HttpGet("{token}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Get(string token)
    {
        var result = await Mediator.Send(new GetPublicTrackingQuery(token));
        if (!result.Success || result.Data is null)
        {
            logger.LogDebug("Tracking token lookup failed (linkId omitted).");
            return NotFound(new { success = false, message = "This link is no longer active" });
        }

        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return Ok(result);
    }
}

[AllowAnonymous]
[ApiController]
[Route("t")]
public class PublicTrackingPageController : ControllerBase
{
    [HttpGet("{token}")]
    public IActionResult Page(string token)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var html = System.IO.File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "track", "index.html"))
            ? System.IO.File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "track", "index.html"))
            : MinimalTrackingHtml(token);
        html = html.Replace("{{TOKEN}}", System.Net.WebUtility.HtmlEncode(token));
        return Content(html, "text/html");
    }

    private static string MinimalTrackingHtml(string token)
    {
        var safe = System.Text.Json.JsonSerializer.Serialize(token);
        return """
        <!DOCTYPE html>
        <html lang="en">
        <head>
          <meta charset="utf-8"/>
          <meta name="viewport" content="width=device-width,initial-scale=1"/>
          <meta name="robots" content="noindex"/>
          <title>SheikhGo Live Track</title>
          <style>
            *{box-sizing:border-box}
            body{font-family:system-ui,-apple-system,sans-serif;margin:0;background:#0f172a;color:#f8fafc;
              -webkit-font-smoothing:antialiased;padding:env(safe-area-inset-top) env(safe-area-inset-right)
              env(safe-area-inset-bottom) env(safe-area-inset-left)}
            .card{padding:1rem 1.1rem;max-width:520px;margin:0 auto}
            #map{min-height:48vh;height:52dvh;background:#1e293b;border-radius:14px;padding:1rem;
              display:flex;align-items:center;justify-content:center;text-align:center;font-size:.95rem;
              position:relative;overflow:hidden}
            #mapframe{position:absolute;inset:0;width:100%;height:100%;border:0}
            [hidden]{display:none!important}
            .eta{font-size:clamp(1.15rem,4vw,1.45rem);font-weight:700;margin:.65rem 0}
            .meta{opacity:.88;font-size:.92rem;line-height:1.55}
            .err{padding:2rem 1rem;text-align:center}
            a.btn{display:inline-block;margin-top:1rem;padding:.85rem 1.35rem;background:#0f766e;color:#fff;
              text-decoration:none;border-radius:12px;font-weight:600;font-size:1rem;touch-action:manipulation}
            h1{font-size:1.05rem;margin:0 0 .35rem}
          </style>
        </head>
        <body>
          <div class="card" id="app"><p>Loading…</p></div>
          <script>
            const token = __TOKEN__;
            const api = '/api/public/tracking/' + encodeURIComponent(token);
            const app = document.getElementById('app');
            let shown = null, shownAt = 0;
            // An older position stays on the map; the page says how old it is.
            const RECENT_SECONDS = 120;
            function ageText(s){
              if(s<60) return s+'s ago';
              if(s<3600) return Math.floor(s/60)+' min ago';
              if(s<86400) return Math.floor(s/3600)+' h ago';
              const days = Math.floor(s/86400);
              return days+(days===1?' day ago':' days ago');
            }
            // The frame reloads when it is moved, so move it only after ~30 m and at most every 15 s.
            function showOnMap(pos, underway){
              const frame = document.getElementById('mapframe');
              const note = document.getElementById('mapnote');
              frame.hidden = !pos; note.hidden = !!pos;
              if(!pos){ note.textContent = underway ? 'No position received from the vehicle yet' : 'Position available once driver is en route'; shown = null; return; }
              const moved = !shown || Math.abs(shown.lat-pos.lat)>0.0003 || Math.abs(shown.lng-pos.lng)>0.0003;
              if(frame.src && (!moved || Date.now()-shownAt<15000)) return;
              shown = pos; shownAt = Date.now();
              const box = [pos.lng-0.01, pos.lat-0.008, pos.lng+0.01, pos.lat+0.008].map(n=>n.toFixed(5)).join(',');
              frame.src = 'https://www.openstreetmap.org/export/embed.html?layer=mapnik&bbox='+encodeURIComponent(box)
                +'&marker='+encodeURIComponent(pos.lat.toFixed(5)+','+pos.lng.toFixed(5));
            }
            async function refresh(){
              try{
                const r = await fetch(api,{cache:'no-store'});
                const j = await r.json();
                const d = j.data || j;
                if(!r.ok || !d || j.success===false){
                  document.getElementById('app').innerHTML='<div class="err"><h2>This link is no longer active</h2><a class="btn" href="tel:+92420000000">Call SheikhGo support</a></div>';
                  return;
                }
                const pos = d.position;
                const ago = pos ? Math.max(0, Math.round((Date.now()-new Date(pos.fixTime).getTime())/1000)) : null;
                const old = ago!=null && ago>RECENT_SECONDS;
                const brand = d.brand||{};
                const brandName = brand.name||'SheikhGo';
                const phone = (brand.supportPhone||'').replace(/[^\d+]/g,'');
                const trafficNote = d.trafficLevel && d.etaSource==='GoogleRoutes'
                  ? (' · '+d.trafficLevel+' traffic'+(d.trafficDelayMinutes>0?(' (+'+d.trafficDelayMinutes+' min)'):''))
                  : (d.etaSource==='HaversineEstimate'?' · estimated':'');
                if(!document.getElementById('map')) app.innerHTML = `
                  <h1 id="title" style="font-size:1.1rem;margin:0 0 .5rem"></h1>
                  <div class="eta" id="eta"></div>
                  <div id="map"><span id="mapnote"></span><iframe id="mapframe" title="Vehicle location" hidden></iframe></div>
                  <div class="meta">
                    <div><strong id="driver"></strong> <span id="vehicle"></span></div>
                    <div id="pickup"></div>
                    <div id="updated"></div>
                  </div>
                  <a class="btn" id="support">Call SheikhGo support</a>`;
                // textContent only: names and addresses are typed by people.
                const set = (id, text) => { document.getElementById(id).textContent = text; };
                document.title = brandName+' Live Track';
                set('title', brandName+' · ' + (d.state||''));
                set('eta', d.state==='Arrived' ? 'Your driver is here'
                  : d.etaMinutes!=null ? ('ETA ~ '+d.etaMinutes+' min'+(old?' · from the last known position':trafficNote)) : '');
                set('driver', d.driverFirstName||'Driver');
                set('vehicle', '· '+(d.vehicle?.description||'')+' ('+(d.vehicle?.plate||'')+')');
                set('pickup', 'Pickup: '+(d.pickup?.address||'—'));
                set('updated', ago==null ? '' : old ? ('Last known position · '+ageText(ago))
                  : ((pos.speedKmh||0).toFixed(0)+' km/h · Last updated '+ageText(ago)));
                set('support', 'Call '+(phone ? brandName : 'SheikhGo support'));
                document.getElementById('support').href = 'tel:'+(phone||'+92420000000');
                showOnMap(pos, ['EnRoute','Arriving','Arrived','InProgress'].includes(d.state));
              }catch(e){
                document.getElementById('app').innerHTML='<div class="err"><h2>This link is no longer active</h2></div>';
              }
            }
            refresh();
            setInterval(refresh, 5000);
          </script>
        </body>
        </html>
        """.Replace("__TOKEN__", safe);
    }
}

public record UpsertAutomationRuleRequest(
    bool IsEnabled,
    int? AccountId,
    string? TemplateName,
    int OffsetMinutes,
    bool NotifyBooker,
    bool IsUrgent);

public record RecordConsentRequest(string? WaId, string? Note);

import {
  humanizeTool,
  isFailedMode,
  looksLikeActionRequest,
  pageContextFromUrl,
  pageVehicleIdFromUrl,
  parseBriefingBody,
  quickChips,
  sortBriefing,
  traceLabel
} from './ai-dock.util';

describe('ai-dock.util', () => {
  it('labels routes for "Looking at"', () => {
    expect(pageContextFromUrl('/vehicles')).toBe('Vehicles');
    expect(pageContextFromUrl('/fleet-v2/assignments?x=1')).toBe('Fleet · Assignments');
    expect(pageContextFromUrl('/gps-tracking/live-map')).toBe('GPS tracking · Live map');
    expect(pageContextFromUrl('/vehicles/42')).toBe('Vehicles');
    expect(pageContextFromUrl('')).toBe('Dashboard');
  });

  it('reads the selected vehicle from the page URL', () => {
    expect(pageVehicleIdFromUrl('/gps-tracking/history?vehicleId=2005&preset=today')).toBe(2005);
    expect(pageVehicleIdFromUrl('/gps-tracking/live?vehicleId=12#map')).toBe(12);
    expect(pageVehicleIdFromUrl('/gps-tracking/history')).toBeNull();
    expect(pageVehicleIdFromUrl('/gps-tracking/history?vehicleId=BWY217')).toBeNull();
    expect(pageVehicleIdFromUrl('/gps-tracking/history?vehicleId=0')).toBeNull();
    expect(pageVehicleIdFromUrl(null)).toBeNull();
  });

  it('routes commands to the approval path and questions to the read path', () => {
    expect(looksLikeActionRequest('Assign Imran to BWY 217 tomorrow 8 AM')).toBeTrue();
    expect(looksLikeActionRequest('Imran ko kal subah 8 baje se BWY 217 de do')).toBeTrue();
    expect(looksLikeActionRequest('Close ASN-001001')).toBeTrue();
    expect(looksLikeActionRequest('Which vehicles haven’t moved today?')).toBeFalse();
    expect(looksLikeActionRequest('Show fuel cost per km for November')).toBeFalse();
    expect(looksLikeActionRequest('Can you assign Imran to BWY 217?')).toBeTrue();
  });

  it('humanizes tool names', () => {
    expect(humanizeTool('GetFleetHealth')).toBe('fleet health');
    expect(humanizeTool('get_live_positions')).toBe('live positions');
    expect(humanizeTool('fleet.listVehicles')).toBe('vehicles');
  });

  it('builds the trace chip text', () => {
    expect(traceLabel(['get_live_positions', 'get_assignments', 'pending_confirm'], 1234))
      .toBe('Checked live positions and assignments · 1.2 s');
    expect(traceLabel([], 800)).toBe('Answered · 0.8 s');
    expect(traceLabel([], null)).toBeNull();
  });

  it('parses and orders the morning briefing', () => {
    const items = sortBriefing(parseBriefingBody('• 0 vehicles offline\n• 2 maintenance due (7 days)\n• 1 critical alerts open'));
    expect(items.map(i => i.tone)).toEqual(['red', 'amber', 'neutral']);
    expect(items[0].title).toBe('1 critical alerts open');
  });

  it('drops the mcp:/tool: prefix and loop markers from the trace', () => {
    expect(humanizeTool('mcp:get_vehicle')).toBe('vehicle');
    expect(humanizeTool('tool:get_vehicle_stops')).toBe('vehicle stops');
    expect(traceLabel(['llm_chat', 'mcp_bridge', 'mcp:get_live_positions', 'mcp_tool_loop'], 1000))
      .toBe('Checked live positions · 1.0 s');
  });

  it('treats error modes as failed answers', () => {
    expect(isFailedMode('mcp+llm_error')).toBeTrue();
    expect(isFailedMode('confirm_failed')).toBeTrue();
    expect(isFailedMode('mcp+llm')).toBeFalse();
    expect(isFailedMode(undefined)).toBeFalse();
  });

  it('quick chips ask about the page vehicle, or wait for a plate', () => {
    const onPage = quickChips(2005);
    expect(onPage.map(c => c.label)).toEqual(['Where is it?', "Today's playback", 'Alerts', 'Offline vehicles']);
    expect(onPage.every(c => c.send)).toBeTrue();

    const noVehicle = quickChips(null);
    expect(noVehicle[0]).toEqual({ label: 'Where is…', text: 'Where is ', send: false });
    expect(noVehicle[3].send).toBeTrue();
  });
});

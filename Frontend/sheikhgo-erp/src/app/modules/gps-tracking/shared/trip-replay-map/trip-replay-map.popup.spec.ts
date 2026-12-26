import { replayEventPopupHtml, replayStopPopupHtml } from './trip-replay-map.component';

/**
 * QA R5-SEC-01 / R5-SEC-02: the replay map hands these strings to google.maps.InfoWindow.setContent,
 * which renders HTML. An event label carries a geofence name a user typed, so a name such as
 * "<img src=x onerror=…>" used to become a live element when the dot was clicked.
 */
describe('trip replay map info-window HTML', () => {
  const render = (html: string): HTMLElement => {
    // an inert document: nothing in it loads or runs, we only look at what the markup would create
    const doc = document.implementation.createHTMLDocument('');
    doc.body.innerHTML = html;
    return doc.body;
  };

  it('shows an event label as text, whatever a geofence is called', () => {
    const html = replayEventPopupHtml('Entered <img src=x onerror=alert(1)>', '22 Dec, 10:15');
    const body = render(html);

    expect(body.querySelector('img')).toBeNull();
    expect(body.querySelector('strong')?.textContent).toBe('Entered <img src=x onerror=alert(1)>');
    expect(html).toContain('&lt;img src=x onerror=alert(1)&gt;');
  });

  it('keeps a script tag in a label as text', () => {
    const body = render(replayEventPopupHtml('<script>alert(1)</script>', 'now'));

    expect(body.querySelector('script')).toBeNull();
    expect(body.textContent).toContain('<script>alert(1)</script>');
  });

  it('shows a stop address as text', () => {
    const html = replayStopPopupHtml('Stop', '<b onmouseover=alert(1)>GT Road</b>, Lahore, Punjab', '10:15 AM', 12);
    const body = render(html);

    expect(body.querySelector('b')).toBeNull();
    expect(body.querySelectorAll('[onmouseover]').length).toBe(0);
    expect(body.textContent).toContain('GT Road');
    expect(body.textContent).toContain('10:15 AM · 12 min');
  });

  it('still lays an ordinary stop out as before: kind and street in bold, the rest below', () => {
    const body = render(replayStopPopupHtml('Parking', 'Main Boulevard, Gulberg, Lahore', '9:00 PM', 180));

    expect(body.querySelector('strong')?.textContent).toContain('Parking — ');
    expect(body.textContent).toContain('9:00 PM · 180 min');
    expect(body.querySelector('strong')?.textContent).not.toContain('<');
  });

  it('says so when a stop has no address', () => {
    expect(render(replayStopPopupHtml('Stop', null, '9:00 PM', 5)).textContent).toContain('Stop — Address unavailable');
  });
});

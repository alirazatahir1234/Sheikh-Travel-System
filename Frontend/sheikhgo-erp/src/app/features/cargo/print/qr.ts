import qrcode from 'qrcode-generator';

/** A QR code as one SVG path, with the four empty modules around it that scanners need. */
export function qrPath(text: string): { size: number; path: string } {
  const qr = qrcode(0, 'M');
  qr.addData(text);
  qr.make();
  const n = qr.getModuleCount();
  let path = '';
  for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) if (qr.isDark(y, x)) {
    let w = 1;
    while (x + w < n && qr.isDark(y, x + w)) w++;
    path += `M${x + 4} ${y + 4}h${w}v1h-${w}z`;
    x += w;
  }
  return { size: n + 8, path };
}

/** What the printed code opens. `p` is the package on a label; it is ignored for now but stays on the paper. */
export function scanUrl(publicCode: string, packageNo?: number): string {
  return `${location.origin}/cargo/q/${encodeURIComponent(publicCode)}${packageNo ? `?p=${packageNo}` : ''}`;
}

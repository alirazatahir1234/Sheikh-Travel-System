import * as XLSX from 'xlsx';
import { ExportColumn, ExportService } from './export.service';

/**
 * QA R5-SEC-01 follow-up: plates, vehicle and driver names and addresses typed by users reach these exports
 * (GPS trips, history, analytics, reports). A CSV cell that starts with = + - @ runs as a formula when the
 * file is opened in a spreadsheet.
 */
describe('ExportService (formula injection)', () => {
  type Row = Record<string, string | number | null>;
  let files: Blob[];

  beforeEach(() => {
    files = [];
    // SheetJS saves through an object URL and a clicked <a download>: keep the file instead of downloading it.
    spyOn(URL, 'createObjectURL').and.callFake((file: Blob | MediaSource) => { files.push(file as Blob); return 'blob:export'; });
    spyOn(URL, 'revokeObjectURL');
    spyOn(HTMLAnchorElement.prototype, 'click');
  });

  const columns = (row: Row): ExportColumn<Row>[] => Object.keys(row).map((header) => ({ header, accessor: (r: Row) => r[header] }));

  async function csvLines(row: Row): Promise<string[]> {
    new ExportService().exportCsv([row], columns(row), { filename: 'trips' });
    expect(files.length).toBe(1);
    return (await files[0].text()).replace(/^\ufeff/, '').split('\n');
  }

  it('writes a CSV cell a spreadsheet would run as a formula as text', async () => {
    const lines = await csvLines({
      plate: '=HYPERLINK("http://x","1")', name: '+SUM(A1)', driver: '@cmd', place: '-2+3+cmd|x', note: '\tx',
    });

    expect(lines[0]).toBe('plate,name,driver,place,note');
    expect(lines[1]).toBe(`"'=HYPERLINK(""http://x"",""1"")",'+SUM(A1),'@cmd,'-2+3+cmd|x,'\tx`);
  });

  it('leaves ordinary text, numbers, signed figures and the "-" placeholder as they are', async () => {
    const lines = await csvLines({
      plate: 'LEB-8825', km: -7, amount: '-12.5', total: '-1,200.50', phone: '+923001234567', fuel: '-', model: 'Corolla, GLi', empty: null,
    });

    expect(lines[1]).toBe('LEB-8825,-7,-12.5,"-1,200.50",+923001234567,-,"Corolla, GLi",');
  });

  it('keeps the Excel file as typed: there a text cell is never a formula', async () => {
    new ExportService().exportExcel([{ plate: '=HYPERLINK("http://x","1")' }], columns({ plate: '' }), { filename: 'trips' });

    const book = XLSX.read(new Uint8Array(await files[0].arrayBuffer()), { type: 'array', cellFormula: true });
    const cell = book.Sheets[book.SheetNames[0]]['A2'];
    expect(cell.t).toBe('s');
    expect(cell.v).toBe('=HYPERLINK("http://x","1")');
    expect(cell.f).toBeUndefined();
  });
});

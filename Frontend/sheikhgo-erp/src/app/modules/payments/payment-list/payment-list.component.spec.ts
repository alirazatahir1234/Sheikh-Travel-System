import { Payment } from '../../../core/models/payment.model';
import { paymentsToCsv } from './payment-list.component';

function makePayment(overrides: Partial<Payment> = {}): Payment {
  return {
    id: 5,
    bookingId: 42,
    amount: 1500.5,
    paymentMethod: 'Cash',
    status: 'Paid',
    paymentDate: '2026-12-01T10:00:00Z',
    createdAt: '2026-12-01T10:00:00Z',
    ...overrides
  };
}

describe('paymentsToCsv', () => {
  const HEADER = 'ID,Booking ID,Amount,Method,Status,Date,Reference,Notes';

  /** The Reference and Notes cells of the one data line (everything after the Date cell). */
  function freeText(payment: Payment): string {
    const [header, line] = paymentsToCsv([payment]).split(/\n(.*)/s);
    expect(header).toBe(HEADER);
    return line.split(',').slice(6).join(',');
  }

  it('keeps the columns the export always had', () => {
    const date = new Date('2026-12-01T10:00:00Z').toLocaleDateString();
    const expectedDate = /[",\r\n]/.test(date) ? `"${date}"` : date;

    expect(paymentsToCsv([makePayment({ transactionReference: 'TXN-1', notes: 'Advance' })]))
      .toBe(`${HEADER}\n5,42,1500.5,Cash,Paid,${expectedDate},TXN-1,Advance`);
  });

  it('stops a spreadsheet from running a reference or a note as a formula', () => {
    for (const value of ['=HYPERLINK("http://evil","x")', '+1+1', '-2+3', '@SUM(A1)', '\tcmd', '\rcmd']) {
      const reference = freeText(makePayment({ transactionReference: value }));
      expect(reference.replace(/^"/, '').startsWith("'")).withContext(`reference ${value}`).toBeTrue();
      const notes = freeText(makePayment({ transactionReference: 'R1', notes: value })).replace(/^R1,/, '');
      expect(notes.replace(/^"/, '').startsWith("'")).withContext(`notes ${value}`).toBeTrue();
    }
  });

  it('quotes commas, quotes and line breaks so a note stays in its column', () => {
    expect(freeText(makePayment({ transactionReference: 'R1', notes: 'Paid by "Ali", cash\nsecond line' })))
      .toBe('R1,"Paid by ""Ali"", cash\nsecond line"');
  });

  it('writes the amount as a plain number', () => {
    expect(paymentsToCsv([makePayment({ amount: 999.5 })]).split('\n')[1].startsWith('5,42,999.5,Cash,Paid,')).toBeTrue();
  });
});

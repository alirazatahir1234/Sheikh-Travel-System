import { productHome } from './product-home';

describe('productHome', () => {
  const all = (): boolean => true;
  const only = (...codes: string[]) => (code: string): boolean => codes.includes(code);

  it('leaves a company with GPS or Fleet on the dashboard, whatever else it bought', () => {
    expect(productHome(['DASHBOARD', 'GPS', 'FLEET', 'TRAVEL_AGENCY'], all)).toBeNull();
    expect(productHome(['DASHBOARD', 'FLEET', 'RENTAL', 'CARGO_CLEARANCE'], all)).toBeNull();
  });

  it('opens the product a company bought without GPS', () => {
    expect(productHome(['DASHBOARD', 'ACCESS', 'TRAVEL_AGENCY'], all)).toBe('/travel');
    expect(productHome(['DASHBOARD', 'ACCESS', 'CARGO_CLEARANCE'], all)).toBe('/cargo-clearance');
    expect(productHome(['DASHBOARD', 'ACCESS', 'CARGO_CLEARANCE'], only('Cargo.Consignments.View'))).toBe('/cargo');
  });

  it('opens the product the user may see when the company has both', () => {
    const both = ['TRAVEL_AGENCY', 'CARGO_CLEARANCE'];

    expect(productHome(both, all)).toBe('/travel');
    expect(productHome(both, only('Cargo.View'))).toBe('/cargo-clearance');
  });

  it('gives a user without either permission the profile, never a page that would send them back', () => {
    expect(productHome(['TRAVEL_AGENCY'], only('Cargo.View'))).toBe('/profile');
  });

  it('changes nothing for a company whose modules name no product (paused or restricted)', () => {
    expect(productHome(['BILLING', 'ACCESS'], all)).toBeNull();
    expect(productHome([], all)).toBeNull();
  });
});

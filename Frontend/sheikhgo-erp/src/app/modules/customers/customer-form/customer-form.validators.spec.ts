import { FormControl } from '@angular/forms';

import {
  CUSTOMER_LIMITS,
  addressTextValidator,
  customerIdentityNumberValidator,
  customerPhoneValidator,
  isNumericForeignIdentityNumber,
  isSameEmail,
  isSamePhone,
  isValidCustomerIdentityNumber,
  isValidCustomerPhone,
  normalizeCustomerIdentityNumber,
  phoneLookupTerm,
  plainTextValidator
} from './customer-form.validators';

/**
 * The same cases as the API's CustomerValidationTests (Backend/SheikhTravelSystem.Tests/Customers):
 * the form must give the answer the server gives.
 */
describe('customer form rules', () => {
  describe('identity number (CNIC)', () => {
    const accepted = [
      '',
      '   ',
      '35201-1234567-1', // what the OCR path writes
      '3520112345671',
      '35201 1234567 1',
      'AB1234567', // passport
      'A-12345',
      '123456789', // a number-only passport
      '784-1985-1234567-1', // Emirates ID
      '1400-0100-12345'
    ];
    const refused = [
      '12345', // the value QA saved
      '123456',
      '1234',
      'AB12',
      'abcde',
      '-----',
      '35201-1234567-1-99999999',
      '35201/1234567/1',
      '<script>1</script>'
    ];

    for (const value of accepted) {
      it(`accepts "${value}"`, () => {
        expect(isValidCustomerIdentityNumber(value)).toBeTrue();
        expect(customerIdentityNumberValidator()(new FormControl(value))).toBeNull();
      });
    }

    for (const value of refused) {
      it(`refuses "${value}"`, () => {
        expect(isValidCustomerIdentityNumber(value)).toBeFalse();
        expect(customerIdentityNumberValidator()(new FormControl(value))).toEqual({ identityNumber: true });
      });
    }

    it('accepts null and undefined (the field is optional)', () => {
      expect(isValidCustomerIdentityNumber(null)).toBeTrue();
      expect(isValidCustomerIdentityNumber(undefined)).toBeTrue();
    });

    it('stores a CNIC in the format the OCR path writes', () => {
      expect(normalizeCustomerIdentityNumber('3520112345671')).toBe('35201-1234567-1');
      expect(normalizeCustomerIdentityNumber('35201 1234567 1')).toBe('35201-1234567-1');
      expect(normalizeCustomerIdentityNumber('  35201-1234567-1 ')).toBe('35201-1234567-1');
    });

    it('leaves a foreign document number as it was entered', () => {
      expect(normalizeCustomerIdentityNumber('AB1234567')).toBe('AB1234567');
      expect(normalizeCustomerIdentityNumber('  AB  1234567 ')).toBe('AB 1234567');
      expect(normalizeCustomerIdentityNumber('1400-0100-12345')).toBe('1400-0100-12345');
      expect(normalizeCustomerIdentityNumber('784-1985-1234567-1')).toBe('784-1985-1234567-1');
    });

    it('stores an empty value as null', () => {
      expect(normalizeCustomerIdentityNumber('')).toBeNull();
      expect(normalizeCustomerIdentityNumber('   ')).toBeNull();
      expect(normalizeCustomerIdentityNumber(null)).toBeNull();
    });

    it('flags a valid number that is not a 13-digit CNIC, and nothing else', () => {
      expect(isNumericForeignIdentityNumber('123456789')).toBeTrue();
      expect(isNumericForeignIdentityNumber('35201-123456-1')).toBeTrue(); // 12 digits: a likely typo
      expect(isNumericForeignIdentityNumber('35201-1234567-1')).toBeFalse();
      expect(isNumericForeignIdentityNumber('3520112345671')).toBeFalse();
      expect(isNumericForeignIdentityNumber('AB1234567')).toBeFalse();
      expect(isNumericForeignIdentityNumber('12345')).toBeFalse(); // invalid: the error shows instead
      expect(isNumericForeignIdentityNumber('')).toBeFalse();
    });
  });

  describe('phone', () => {
    const accepted = [
      '03001234567',
      '+923001234567',
      '923001234567',
      '0300-1234567',
      '+92 (300) 123 4567',
      '051-1234567',
      '1234567',
      '  03001234567  ' // the form trims before it sends
    ];
    const refused = [
      'abcdefgh', // the value QA saved
      '0300-CALL-NOW',
      '123456',
      '1234567890123456',
      '0300+1234567',
      '0300.1234567',
      '03001234567 ext 2'
    ];

    for (const value of accepted) {
      it(`accepts "${value}"`, () => {
        expect(isValidCustomerPhone(value)).toBeTrue();
        expect(customerPhoneValidator()(new FormControl(value))).toBeNull();
      });
    }

    for (const value of refused) {
      it(`refuses "${value}"`, () => {
        expect(isValidCustomerPhone(value)).toBeFalse();
        expect(customerPhoneValidator()(new FormControl(value))).toEqual({ phone: true });
      });
    }

    it('leaves an empty phone to the required validator', () => {
      expect(customerPhoneValidator()(new FormControl(''))).toBeNull();
      expect(customerPhoneValidator()(new FormControl('   '))).toBeNull();
    });
  });

  describe('names, nationality and address', () => {
    it('refuses angle brackets and control characters in a name', () => {
      for (const value of ['<script>alert(1)</script>', 'Ahmed <b>Khan', 'Ahmed\tKhan', 'Ahmed\nKhan', 'Pakistani>']) {
        expect(plainTextValidator()(new FormControl(value))).toEqual({ plainText: true });
      }
    });

    it('accepts real names', () => {
      for (const value of ['', "Muhammad Ali O'Brien-Khan Jr.", 'محمد علی', 'José Ángel & Sons (Pvt.) Ltd', 'می\u200cخواهم']) {
        expect(plainTextValidator()(new FormControl(value))).toBeNull();
      }
    });

    it('lets an address run over several lines but refuses other control characters', () => {
      expect(addressTextValidator()(new FormControl('House 12 <near> Park\r\nF-7/2, Islamabad'))).toBeNull();
      expect(addressTextValidator()(new FormControl(''))).toBeNull();
      expect(addressTextValidator()(new FormControl('House 12\u0000, F-7'))).toEqual({ controlChars: true });
    });

    it('uses the Customers column sizes', () => {
      expect(CUSTOMER_LIMITS.phone).toBe(20);
      expect(CUSTOMER_LIMITS.email).toBe(200);
      expect(CUSTOMER_LIMITS.address).toBe(500);
      expect(CUSTOMER_LIMITS.identityNumberMax).toBe(20);
      expect(CUSTOMER_LIMITS.fatherOrHusbandName).toBe(200);
      expect(CUSTOMER_LIMITS.nationality).toBe(120);
    });
  });

  describe('possible duplicates', () => {
    it('searches for the last seven digits of a valid phone', () => {
      expect(phoneLookupTerm('+92 300 1234567')).toBe('1234567');
      expect(phoneLookupTerm('0300-1234567')).toBe('1234567');
      expect(phoneLookupTerm('12345')).toBeNull();
      expect(phoneLookupTerm('abc')).toBeNull();
      expect(phoneLookupTerm('')).toBeNull();
    });

    it('treats one number written three ways as the same phone', () => {
      expect(isSamePhone('03001234567', '+92 300 1234567')).toBeTrue();
      expect(isSamePhone('923001234567', '0300-1234567')).toBeTrue();
      expect(isSamePhone('051-1234567', '+92 51 1234567')).toBeTrue();
    });

    it('does not confuse numbers that only share an ending', () => {
      expect(isSamePhone('03001234567', '03011234567')).toBeFalse();
      expect(isSamePhone('1234567', '03001234567')).toBeFalse();
      expect(isSamePhone('', '03001234567')).toBeFalse();
      expect(isSamePhone(null, null)).toBeFalse();
    });

    it('compares e-mail addresses without case or outer spaces', () => {
      expect(isSameEmail(' Ahmed@Example.com ', 'ahmed@example.com')).toBeTrue();
      expect(isSameEmail('ahmed@example.com', 'ahmed.k@example.com')).toBeFalse();
      expect(isSameEmail('', '')).toBeFalse();
      expect(isSameEmail(null, undefined)).toBeFalse();
    });
  });
});

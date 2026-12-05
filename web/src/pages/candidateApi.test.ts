import { describe, expect, it } from 'vitest';
import { formatDate, NEXT_CONSENT, shiftDate, utcToday } from './candidateApi';

describe('candidate dates (spec 0010, Requirements 2 and 5)', () => {
  it('reads today as the UTC calendar date, as the server does', () => {
    expect(utcToday(new Date('2026-12-05T23:30:00-03:00'))).toBe('2026-12-06');
    expect(utcToday(new Date('2026-12-05T00:30:00+03:00'))).toBe('2026-12-04');
  });

  it('moves a date by years and days in the UTC calendar; 29 February plus a year is 28 February, as on the server', () => {
    expect(shiftDate('2026-12-05', { years: 1 })).toBe('2027-12-05');
    expect(shiftDate('2026-12-05', { years: -2 })).toBe('2024-12-05');
    expect(shiftDate('2026-12-31', { days: 1 })).toBe('2027-01-01');
    expect(shiftDate('2028-02-29', { years: 1 })).toBe('2029-02-28');
    expect(shiftDate('2028-02-29', { years: -2 })).toBe('2026-02-28');
    expect(shiftDate('2028-02-29', { years: 4 })).toBe('2032-02-29');
  });

  it('shows a calendar date in the person’s language without shifting it a day', () => {
    expect(formatDate('2027-12-05', 'en')).toBe('Dec 5, 2027');
    expect(formatDate('2027-12-05', 'tr')).toBe('5 Ara 2027');
    expect(formatDate('2027-01-01', 'en')).toBe('Jan 1, 2027');
  });

  it('allows exactly one next consent status for each status', () => {
    expect(NEXT_CONSENT).toEqual({ NotGiven: 'Given', Given: 'Withdrawn', Withdrawn: 'Given' });
  });
});

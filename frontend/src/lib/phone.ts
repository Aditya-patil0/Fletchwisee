import { COUNTRY_DIAL_CODES } from '../data/locations';

export interface PhoneParts {
  countryIso: string;
  /** The number without the country code. */
  phoneNumber: string;
}

const dialDigits = (dial: string) => dial.replace(/\D/g, '');

/**
 * Takes the country code out of a number that was typed or pasted with it, because the code is chosen separately and
 * would be saved twice. "+44 7700 900123" also chooses the United Kingdom. A number without a code stays as typed.
 */
export function splitPhone(phoneNumber: string, countryIso: string): PhoneParts {
  const typed = phoneNumber.trim();
  const digits = typed.replace(/\D/g, '');

  if (typed.startsWith('+') || digits.startsWith('00')) {
    const full = typed.startsWith('+') ? digits : digits.slice(2);
    // The chosen country first, because the United States and Canada share a code. Then the longest code.
    const match = [...COUNTRY_DIAL_CODES]
      .sort(
        (a, b) =>
          Number(b.iso === countryIso) - Number(a.iso === countryIso) || b.dial.length - a.dial.length
      )
      .find(({ dial }) => full.startsWith(dialDigits(dial)));
    if (match) {
      return { countryIso: match.iso, phoneNumber: full.slice(dialDigits(match.dial).length) };
    }
  } else if (countryIso === 'IN' && digits.length === 12 && digits.startsWith('91')) {
    // Indian numbers have 10 digits, so this is one with the code but without the plus.
    return { countryIso, phoneNumber: digits.slice(2) };
  }
  return { countryIso, phoneNumber };
}

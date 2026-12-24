/** Drops the spaces, dashes and brackets people type and turns a leading 00 into +, giving the E.164 form the API expects. */
export function normalizePhone(value: string): string {
  return value.trim().replace(/[\s().-]/g, "").replace(/^00/, "+");
}

export const isPhone = (value: string) => /^\+[1-9]\d{7,14}$/.test(normalizePhone(value));

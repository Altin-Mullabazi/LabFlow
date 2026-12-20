import { ApiError } from '../../shared/api/client'

/** Albanian texts of the default ASP.NET Identity password rules; an unknown rule is shown as the server sends it. */
const rules: [RegExp, (m: RegExpMatchArray) => string][] = [
  [/at least (\d+) characters/i, (m) => `Të paktën ${m[1]} karaktere.`],
  [/non alphanumeric/i, () => 'Të paktën një simbol (jo shkronjë e as shifër).'],
  [/digit/i, () => 'Të paktën një shifër (0–9).'],
  [/lowercase/i, () => 'Të paktën një shkronjë të vogël (a–z).'],
  [/uppercase/i, () => 'Të paktën një shkronjë të madhe (A–Z).'],
  [/at least (\d+) different characters/i, (m) => `Të paktën ${m[1]} karaktere të ndryshme.`],
]

function translate(rule: string): string {
  for (const [pattern, text] of rules) {
    const match = rule.match(pattern)
    if (match) return text(match)
  }
  return rule
}

export interface PasswordChangeError {
  message: string
  /** The broken password rules, when the server refused the new password. */
  rules: string[]
}

const invalidPrefix = 'The new password is not valid:'

/** Reads the 400 of POST /api/staff/auth/change-password; other errors give null. */
export function passwordChangeError(error: unknown): PasswordChangeError | null {
  if (!(error instanceof ApiError) || error.status !== 400) return null
  const detail = error.detail ?? ''
  if (/current password is not correct/i.test(detail)) return { message: 'Fjalëkalimi aktual nuk është i saktë.', rules: [] }
  if (/must differ/i.test(detail)) return { message: 'Fjalëkalimi i ri duhet të ndryshojë nga ai aktual.', rules: [] }
  if (detail.startsWith(invalidPrefix)) {
    const broken = detail
      .slice(invalidPrefix.length)
      .trim()
      .split(/(?<=\.)\s+(?=[A-Z])/)
      .filter(Boolean)
      .map(translate)
    return { message: 'Fjalëkalimi i ri nuk plotëson rregullat:', rules: broken }
  }
  return { message: detail ? `Kërkesa u refuzua: ${detail}` : 'Kërkesa u refuzua.', rules: [] }
}

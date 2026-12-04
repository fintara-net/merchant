import type { z } from 'zod'

/**
 * A select's value, checked against the allowed values instead of cast. Anything not allowed
 * (including "" for "All") comes back undefined, as the page's search schema would read it.
 */
export function parseOption<T extends z.ZodType>(
  schema: T,
  value: string,
): z.output<T> | undefined {
  const result = schema.safeParse(value)
  return result.success ? result.data : undefined
}

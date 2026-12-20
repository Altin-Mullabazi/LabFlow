/**
 * Maximum lengths of a result, as the server checks them: the constants of
 * LabFlow.Domain/LabProcessing/Entities/Result.cs (ValueMaxLength, UnitMaxLength, NormalRangeMaxLength,
 * InterpretationMaxLength). Change them together.
 */
export const resultLimits = {
  value: 200,
  unit: 50,
  normalRange: 100,
  interpretation: 1000,
} as const

/** The page size of the worklist and validation lists (the API default). */
export const pageSize = 20

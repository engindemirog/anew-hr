import { describe, expect, it } from 'vitest';
import { applicationUrl, nextStage, pipelineUrl, previousStage, STAGES } from './pipelineApi';

describe('pipeline API helpers (spec 0011)', () => {
  it('orders the stages and steps one at a time, with nothing before Screening or after Outcome', () => {
    expect(STAGES).toEqual(['Screening', 'Interview', 'Offer', 'Outcome']);
    expect(STAGES.map(nextStage)).toEqual(['Interview', 'Offer', 'Outcome', undefined]);
    expect(STAGES.map(previousStage)).toEqual([undefined, 'Screening', 'Interview', 'Offer']);
  });

  it('builds the addresses with the ids encoded', () => {
    expect(pipelineUrl('p 1')).toBe('/api/v1/positions/p%201/pipeline');
    expect(applicationUrl('a/1')).toBe('/api/v1/applications/a%2F1');
  });
});

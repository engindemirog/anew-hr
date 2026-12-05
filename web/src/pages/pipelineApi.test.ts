import { describe, expect, it } from 'vitest';
import { applicationUrl, nextStage, pipelineUrl, previousStage, rationaleLength, STAGES } from './pipelineApi';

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

  it('counts a rationale in characters after trimming as the database does: an emoji is one (review round 1, M-1)', () => {
    expect(rationaleLength('  Uygun 👍👍👍 \n')).toBe(9);
    expect(rationaleLength('Uygun! 👍👍👍')).toBe(10);
    expect(rationaleLength('👍'.repeat(1000))).toBe(1000);
    expect(rationaleLength('çğış')).toBe(4);
  });
});

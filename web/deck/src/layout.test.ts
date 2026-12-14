import { describe, expect, it } from 'vitest';
import { cellLayout, gridFor, MAX_CELL } from './layout';

describe('gridFor', () => {
  it('keeps the upright layout on an upright phone', () => {
    expect(gridFor({ columns: 3, rows: 4 }, 390, 844)).toEqual({ columns: 3, rows: 4 });
  });

  it('swaps rows and columns sideways so keys stay big', () => {
    expect(gridFor({ columns: 3, rows: 4 }, 844, 390)).toEqual({ columns: 4, rows: 3 });
    expect(gridFor({ columns: 5, rows: 6 }, 1024, 768)).toEqual({ columns: 6, rows: 5 });
  });
});

describe('cellLayout', () => {
  it('fits the biggest square keys into the space', () => {
    const layout = cellLayout({ columns: 3, rows: 4 }, 366, 700);
    expect(layout.width).toBeLessThanOrEqual(366);
    expect(layout.height).toBeLessThanOrEqual(700);
    expect(layout.cell).toBeGreaterThan(100);
  });

  it('stops growing keys on big screens', () => {
    expect(cellLayout({ columns: 4, rows: 3 }, 1400, 800).cell).toBe(MAX_CELL);
  });

  it('keeps keys usable on a tiny screen', () => {
    expect(cellLayout({ columns: 5, rows: 6 }, 100, 100).cell).toBeGreaterThanOrEqual(24);
  });
});

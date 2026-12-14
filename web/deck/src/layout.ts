export interface GridSize {
  columns: number;
  rows: number;
}

/**
 * Columns and rows for the screen's shape. The deck is designed upright; turned sideways,
 * rows and columns swap so keys stay big. Keys keep their reading order.
 */
export function gridFor(deck: GridSize, width: number, height: number): GridSize {
  const landscape = width > height;
  const tall = deck.rows >= deck.columns;
  return landscape === tall ? { columns: deck.rows, rows: deck.columns } : deck;
}

export interface CellLayout {
  cell: number;
  gap: number;
  width: number;
  height: number;
}

/** Keys stop growing here: on a tablet or a PC screen they would look like tiles, not keys. */
export const MAX_CELL = 176;

/** The biggest square key that fits, with gaps that scale with it. */
export function cellLayout(grid: GridSize, width: number, height: number): CellLayout {
  const gapRatio = 0.14;
  const cellW = width / (grid.columns + gapRatio * (grid.columns - 1));
  const cellH = height / (grid.rows + gapRatio * (grid.rows - 1));
  const cell = Math.max(24, Math.min(MAX_CELL, Math.floor(Math.min(cellW, cellH))));
  const gap = Math.max(6, Math.round(cell * gapRatio));
  return {
    cell,
    gap,
    width: cell * grid.columns + gap * (grid.columns - 1),
    height: cell * grid.rows + gap * (grid.rows - 1),
  };
}

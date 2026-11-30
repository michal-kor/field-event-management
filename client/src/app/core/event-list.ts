import { EventSummary } from './models';

const TERMINAL = new Set(['Completed', 'Cancelled']);

/**
 * Pure function that applies a real-time update to the list of active events:
 * - new event        -> added at the top
 * - existing event   -> replaced in place
 * - closed/cancelled -> removed (the list shows active events only)
 * Kept outside the component so it is unit-tested without rendering anything.
 */
export function applyEventUpdate(list: readonly EventSummary[], update: EventSummary): EventSummary[] {
  const exists = list.some(e => e.id === update.id);
  if (TERMINAL.has(update.status)) {
    return list.filter(e => e.id !== update.id);
  }
  return exists ? list.map(e => (e.id === update.id ? update : e)) : [update, ...list];
}

import { applyEventUpdate } from './event-list';
import { EventSummary } from './models';

function event(id: string, overrides: Partial<EventSummary> = {}): EventSummary {
  return {
    id,
    title: `Event ${id}`,
    description: null,
    sourceId: 'sensor-north',
    status: 'New',
    priority: 'High',
    assignedTechnicianId: null,
    locationText: null,
    occurredAt: '2026-11-26T08:00:00Z',
    createdAt: '2026-11-26T08:00:01Z',
    updatedAt: '2026-11-26T08:00:01Z',
    ...overrides
  };
}

describe('applyEventUpdate', () => {
  it('adds a new event at the top', () => {
    const result = applyEventUpdate([event('a')], event('b'));
    expect(result.map(e => e.id)).toEqual(['b', 'a']);
  });

  it('replaces an existing event in place', () => {
    const result = applyEventUpdate([event('a'), event('b')], event('b', { status: 'Assigned' }));
    expect(result.map(e => e.id)).toEqual(['a', 'b']);
    expect(result[1].status).toBe('Assigned');
  });

  it.each(['Completed', 'Cancelled'] as const)('removes an event that became %s', status => {
    const result = applyEventUpdate([event('a'), event('b')], event('a', { status }));
    expect(result.map(e => e.id)).toEqual(['b']);
  });

  it('does not mutate the input list', () => {
    const list = [event('a')];
    applyEventUpdate(list, event('b'));
    expect(list).toHaveLength(1);
  });
});

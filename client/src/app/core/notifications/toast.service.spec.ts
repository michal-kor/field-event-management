import { ToastService } from './toast.service';

describe('ToastService', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('shows the newest toast first and keeps at most 5', () => {
    const service = new ToastService();
    for (let i = 1; i <= 7; i++) service.show({ kind: 'info', title: `t${i}`, body: '' });

    const titles = service.toasts().map(t => t.title);
    expect(titles).toEqual(['t7', 't6', 't5', 't4', 't3']);
  });

  it('dismisses a toast automatically after its duration', () => {
    const service = new ToastService();
    service.show({ kind: 'alert', title: 'New event', body: '' }, 1000);
    expect(service.toasts()).toHaveLength(1);

    vi.advanceTimersByTime(1000);
    expect(service.toasts()).toHaveLength(0);
  });
});

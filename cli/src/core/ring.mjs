// Bounded, append-only sequence ring used for results and events.
// Reading is stateless: callers pass the cursor they already have.

export class Ring {
  constructor(limit = 2000) {
    this.limit = limit;
    this.items = [];
    this.seq = 0;
    this.dropped = 0;
  }

  push(value) {
    const seq = ++this.seq;
    this.items.push({ seq, value });
    if (this.items.length > this.limit) {
      this.items.splice(0, this.items.length - this.limit);
      this.dropped += 1;
    }
    return seq;
  }

  /**
   * @param {number} cursor
   * @returns {{ items: unknown[], cursor: number, overflow: boolean }}
   */
  since(cursor) {
    const from = Number.isFinite(cursor) && cursor > 0 ? cursor : 0;
    const items = this.items.filter((item) => item.seq > from);
    const next = items.length > 0 ? items[items.length - 1].seq : from;
    const first = this.items.length > 0 ? this.items[0].seq : this.seq + 1;
    return { items: items.map((item) => item.value), cursor: next, overflow: from > 0 && first > from + 1 };
  }

  size() {
    return this.items.length;
  }
}

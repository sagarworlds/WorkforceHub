import { TestBed } from '@angular/core/testing';
import { PaginationComponent } from './pagination.component';

describe('PaginationComponent', () => {
  it('computes range and emits page changes cleanly', () => {
    const fixture = TestBed.createComponent(PaginationComponent);
    const comp = fixture.componentInstance;
    comp.totalItems = 25;
    comp.pageSize = 10;
    comp.currentPage = 2;

    expect(comp.totalPages).toBe(3);
    expect(comp.startItem).toBe(11);
    expect(comp.endItem).toBe(20);

    const emitted: number[] = [];
    comp.pageChange.subscribe(p => emitted.push(p));

    comp.selectPage(3);
    comp.selectPage(99); // out of range ignored
    comp.selectPage(2);  // current page ignored

    expect(emitted).toEqual([3]);
  });
});

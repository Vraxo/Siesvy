// Decides which rows SheetRows.razor renders. Distances are in viewport heights: rows are requested once fewer
// than REFILL are left in the scroll direction, and enough are requested to have AHEAD in hand again.
const REFILL = 1;
const AHEAD = 2;
const BEHIND = 0.75;

export function bindRowWindow(spacerBefore, dotnet) {
  const body = spacerBefore?.parentElement;
  const scroller = body?.closest(".table-scroll");
  if (!scroller) return { dispose() {} };

  const table = body.closest("table");
  let requesting = false;
  let rowHeight = 0;
  let anchor = null;
  let lastTop = scroller.scrollTop;
  let direction = 1;

  // Blazor adds and removes rows between the two spacers, which themselves stay.
  const measure = () => {
    const before = body.firstElementChild;
    const after = body.lastElementChild;
    const view = scroller.getBoundingClientRect();
    return {
      before,
      after,
      start: Number(before.dataset.rows),
      remaining: Number(after.dataset.rows),
      count: body.childElementCount - 2,
      // The sticky header covers the top of the scroller.
      viewTop: table.tHead.getBoundingClientRect().bottom,
      viewBottom: view.bottom,
      rowsTop: before.getBoundingClientRect().bottom,
      rowsBottom: after.getBoundingClientRect().top,
    };
  };

  const firstVisibleRow = ({ before, after, start, count, remaining, viewTop, rowsTop, rowsBottom }) => {
    if (start && viewTop < rowsTop)
      return start - ((rowsTop - viewTop) / before.getBoundingClientRect().height) * start;
    if (remaining && viewTop >= rowsBottom)
      return start + count + ((viewTop - rowsBottom) / after.getBoundingClientRect().height) * remaining;
    let low = 1;
    let high = count;
    while (low < high) {
      const middle = (low + high) >> 1;
      if (body.children[middle].getBoundingClientRect().bottom > viewTop) high = middle;
      else low = middle + 1;
    }
    return start + low - 1;
  };

  const contentTop = (element) =>
    element.getBoundingClientRect().top - scroller.getBoundingClientRect().top + scroller.scrollTop;

  // Spacers only estimate the height of rows that wrap, so replacing one with real rows can shift the content.
  // Undo that shift for the row at the top of the viewport.
  const keepAnchor = () => {
    if (!anchor) return;
    if (anchor.atBottom) scroller.scrollTop = scroller.scrollHeight;
    else if (anchor.row?.isConnected) {
      const shift = contentTop(anchor.row) - anchor.top;
      if (Math.abs(shift) >= 1) scroller.scrollTop += shift;
    }
    anchor = null;
  };
  const observer = new MutationObserver(keepAnchor);
  observer.observe(body, { childList: true });

  const update = async () => {
    if (requesting || !body.isConnected) return;
    if (scroller.scrollTop !== lastTop) direction = scroller.scrollTop > lastTop ? 1 : -1;
    lastTop = scroller.scrollTop;

    const area = measure();
    const viewHeight = area.viewBottom - area.viewTop;
    if (!viewHeight || !area.count) return;
    const missingAbove = area.start > 0 && area.rowsTop > area.viewTop - viewHeight * (direction < 0 ? REFILL : 0.25);
    const missingBelow =
      area.remaining > 0 && area.rowsBottom < area.viewBottom + viewHeight * (direction > 0 ? REFILL : 0.25);
    if (!missingAbove && !missingBelow) return;

    const measured = (area.rowsBottom - area.rowsTop) / area.count;
    rowHeight = rowHeight ? rowHeight * 0.75 + measured * 0.25 : measured;
    const visible = Math.ceil(viewHeight / Math.min(measured, rowHeight)) + 1;
    const first = Math.floor(firstVisibleRow(area));

    // After a jump, get the visible rows on screen first; the next round adds the ones around them.
    const jumped = area.rowsTop >= area.viewBottom || area.rowsBottom <= area.viewTop;
    const above = jumped ? 2 : Math.ceil(visible * (direction < 0 ? AHEAD : BEHIND));
    const below = jumped ? 2 : Math.ceil(visible * (direction > 0 ? AHEAD : BEHIND));
    const start = Math.max(0, first - above);
    const row = body.children[first - area.start + 1];
    anchor = {
      row: row === area.after ? null : row,
      top: row ? contentTop(row) : 0,
      atBottom: scroller.scrollTop > 0 && scroller.scrollTop + scroller.clientHeight >= scroller.scrollHeight - 1,
    };

    requesting = true;
    try {
      await dotnet.invokeMethodAsync("ShowRows", start, first + visible + below - start, rowHeight);
    } finally {
      requesting = false;
    }
    // Follow wherever the user has scrolled to in the meantime.
    requestAnimationFrame(update);
  };

  const resizeObserver = new ResizeObserver(update);
  resizeObserver.observe(scroller);
  resizeObserver.observe(table);
  scroller.addEventListener("scroll", update, { passive: true });

  return {
    dispose() {
      scroller.removeEventListener("scroll", update);
      resizeObserver.disconnect();
      observer.disconnect();
    },
  };
}

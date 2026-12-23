import { bindCellEditor } from "./cellEditor.js";

const bindings = new WeakMap();

export function bind(headerId, dotnet) {
  const root = document.getElementById(headerId);
  if (!root) return;

  const cellEditor = bindCellEditor(root, dotnet);
  let activeResize = null;
  let searchTimer = 0;
  const scheduleSearch = (query) => {
    window.clearTimeout(searchTimer);
    searchTimer = window.setTimeout(() => {
      searchTimer = 0;
      void dotnet.invokeMethodAsync("Search", query);
    }, 120);
  };
  const input = (event) => {
    const searchInput = event.target.closest(".find-panel .search-box input");
    if (searchInput) scheduleSearch(searchInput.value);
  };
  const setVisualWidth = (index, width) => {
    const next = Math.max(90, Math.min(1000, Math.round(width)));
    const column = [
      ...document.querySelectorAll("#column-widths col[data-column-width]"),
    ].find((item) => Number(item.dataset.columnWidth) === index);
    if (!column) return next;

    column.style.width = `${next}px`;
    const table = document.getElementById("data-table");
    const columns = [...document.querySelectorAll("#column-widths col")];
    const total = columns.reduce(
      (sum, item) => sum + (Number.parseFloat(item.style.width) || 0),
      0,
    );
    if (table) table.style.width = `max(100%, ${total}px)`;
    return next;
  };

  const pointerDown = (event) => {
    const handle = event.target.closest("[data-resize-column]");
    if (!handle || event.button !== 0) return;
    event.preventDefault();
    const index = Number(handle.dataset.resizeColumn);
    activeResize = {
      handle,
      index,
      startX: event.clientX,
      startWidth: Number(handle.getAttribute("aria-valuenow")) || 130,
      pointerId: event.pointerId,
    };
    handle.setPointerCapture?.(event.pointerId);
    document.body.classList.add("resizing-column");
  };

  const pointerMove = (event) => {
    if (
      !activeResize ||
      (event.pointerId !== activeResize.pointerId &&
        event.pointerId !== undefined)
    )
      return;
    const width = setVisualWidth(
      activeResize.index,
      activeResize.startWidth + event.clientX - activeResize.startX,
    );
    activeResize.handle.setAttribute("aria-valuenow", String(width));
  };

  const finishResize = () => {
    if (!activeResize) return;
    const { index, handle } = activeResize;
    const width = Number(handle.getAttribute("aria-valuenow")) || 130;
    activeResize = null;
    document.body.classList.remove("resizing-column");
    void dotnet.invokeMethodAsync("SetColumnWidth", index, width);
  };

  const doubleClick = (event) => {
    const handle = event.target.closest("[data-resize-column]");
    if (!handle) return;
    event.preventDefault();
    event.stopPropagation();
    void dotnet.invokeMethodAsync(
      "AutoFitColumn",
      Number(handle.dataset.resizeColumn),
    );
  };

  const keyDown = (event) => {
    const handle = event.target.closest("[data-resize-column]");
    if (handle) {
      const index = Number(handle.dataset.resizeColumn);
      if (event.key === "Home") {
        event.preventDefault();
        void dotnet.invokeMethodAsync("AutoFitColumn", index);
      } else if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
        event.preventDefault();
        const oldWidth = Number(handle.getAttribute("aria-valuenow")) || 130;
        const width = setVisualWidth(
          index,
          oldWidth + (event.key === "ArrowLeft" ? -12 : 12),
        );
        handle.setAttribute("aria-valuenow", String(width));
        void dotnet.invokeMethodAsync("SetColumnWidth", index, width);
      }
      return;
    }

    if (!(event.ctrlKey || event.metaKey)) return;
    const key = event.key.toLowerCase();
    if (key === "f") {
      event.preventDefault();
      event.stopPropagation();
      void dotnet.invokeMethodAsync("OpenSearch");
      return;
    }
    if (!["z", "y", "s", "o", "n", "enter"].includes(key)) return;
    event.preventDefault();
    event.stopPropagation();
    cellEditor.commit();
    void dotnet.invokeMethodAsync("KeyboardShortcut", key, event.shiftKey);
  };

  const paste = (event) => {
    const cell = cellEditor.position(event.target);
    if (!cell) return;
    const text = event.clipboardData?.getData("text/plain");
    if (
      !text ||
      (!text.includes("\t") && !text.includes("\n") && !text.includes("\r"))
    )
      return;
    event.preventDefault();
    cellEditor.commit();
    void dotnet.invokeMethodAsync(
      "PasteCells",
      cell.row,
      cell.column,
      text,
    );
  };

  root.addEventListener("pointerdown", pointerDown);
  root.addEventListener("pointermove", pointerMove);
  root.addEventListener("pointerup", finishResize);
  root.addEventListener("pointercancel", finishResize);
  root.addEventListener("dblclick", doubleClick);
  root.addEventListener("keydown", keyDown);
  root.addEventListener("input", input);
  document.addEventListener("keydown", keyDown);
  document.addEventListener("paste", paste);
  bindings.set(dotnet, () => {
    root.removeEventListener("pointerdown", pointerDown);
    root.removeEventListener("pointermove", pointerMove);
    root.removeEventListener("pointerup", finishResize);
    root.removeEventListener("pointercancel", finishResize);
    root.removeEventListener("dblclick", doubleClick);
    root.removeEventListener("keydown", keyDown);
    root.removeEventListener("input", input);
    window.clearTimeout(searchTimer);
    document.removeEventListener("keydown", keyDown);
    document.removeEventListener("paste", paste);
    cellEditor.dispose();
  });
}

export function focusSearch() {
  const input = document.querySelector(".find-panel .search-box input");
  input?.focus();
  input?.select();
}

export function getMenuPosition(name) {
  const trigger = document.querySelector(`[data-menu-trigger="${name}"]`);
  if (!trigger) return null;
  const bounds = trigger.getBoundingClientRect();
  return [bounds.left, bounds.bottom];
}

export function unbind(dotnet) {
  const dispose = bindings.get(dotnet);
  if (dispose) dispose();
  bindings.delete(dotnet);
}

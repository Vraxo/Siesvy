// Cells are rendered as plain text so scrolling stays cheap. This lays a real <textarea> over the cell
// under the pointer, so a click lands in a native text field, and over the cell that has keyboard focus.
export function bindCellEditor(root, dotnet) {
  let hovered = null;
  let active = null;

  // The cell's text stays in place, ahead of the editor, because it is what sizes the row.
  const place = (cell, editor) => {
    if (!cell.firstChild) cell.append("");
    cell.dataset.editing = "";
    cell.tabIndex = -1;
    cell.append(editor);
  };

  const setText = (cell, text) => {
    cell.firstChild.data = text;
  };

  const attach = (cell) => {
    const existing = cell.querySelector(".cell-editor");
    if (existing) return existing;
    const editor = document.createElement("textarea");
    editor.className = "cell-editor";
    editor.rows = 1;
    editor.wrap = root.classList.contains("wrap-text") ? "soft" : "off";
    editor.spellcheck = false;
    editor.value = cell.textContent;
    editor.setSelectionRange(0, 0);
    const { row, column } = position(cell);
    const heading = root.querySelector(`th[data-column="${column}"] .header-name`);
    editor.setAttribute("aria-label", `${heading?.textContent ?? ""}, row ${row + 1}`);
    place(cell, editor);
    return editor;
  };

  const detach = (cell) => {
    cell.querySelector(".cell-editor")?.remove();
    delete cell.dataset.editing;
    cell.tabIndex = 0;
  };

  const position = (target) => {
    const cell = target.closest?.(".cell-input");
    if (!cell) return null;
    const cellIndex = cell.closest("td").cellIndex;
    const heading = root.querySelector("#table-head tr").cells[cellIndex];
    return {
      row: Number(cell.closest("tr").dataset.originalRow),
      column: Number(heading.dataset.column),
    };
  };

  const commit = (edit = active) => {
    if (!edit || edit.editor.value === edit.original) return;
    edit.original = edit.editor.value;
    void dotnet.invokeMethodAsync("CellEdited", edit.row, edit.column, edit.original);
  };

  const pointerOver = (event) => {
    const cell = event.target.closest(".cell-input");
    if (cell === hovered) return;
    if (hovered && hovered !== active?.cell) detach(hovered);
    hovered = cell;
    if (cell) attach(cell);
  };

  const focusIn = (event) => {
    if (event.target.matches(".cell-input")) {
      attach(event.target).focus();
      return;
    }
    if (!event.target.matches(".cell-editor") || event.target === active?.editor) return;
    const cell = event.target.parentElement;
    active = { cell, editor: event.target, original: event.target.value, ...position(cell) };
    void dotnet.invokeMethodAsync("CellFocused", active.row, active.column);
  };

  const focusOut = (event) => {
    if (event.target !== active?.editor) return;
    const edit = active;
    // Focus is also lost while the row is being re-rendered; wait for that to finish to tell the cases apart.
    queueMicrotask(() => {
      if (edit === active) {
        if (!edit.editor.isConnected) return followRow();
        if (document.activeElement === edit.editor) {
          // Either followRow put it back, or the whole window lost focus and will hand it back later.
          if (!document.hasFocus()) commit(edit);
          return;
        }
        active = null;
      }
      commit(edit);
      if (edit.cell !== hovered) detach(edit.cell);
    });
  };

  const input = (event) => {
    if (event.target === active?.editor) setText(active.cell, active.editor.value);
  };

  // Rendering a row replaces its cells, so carry the editor over to the new cell, or keep what was typed when the
  // row was scrolled out of the window.
  const followRow = () => {
    const { editor, original, row, column } = active;
    const typed = editor.value !== original;
    const heading = root.querySelector(`#table-head th[data-column="${column}"]`);
    const cell = root
      .querySelector(`#table-body tr[data-original-row="${row}"]`)
      ?.cells[heading?.cellIndex]?.querySelector(".cell-input");
    if (!cell) {
      commit();
      active = null;
      return;
    }
    const { selectionStart, selectionEnd } = editor;
    // A textarea reports every line break as \n, so compare against the text as it would report it.
    const text = cell.textContent.replace(/\r\n?/g, "\n");
    cell.querySelector(".cell-editor")?.remove();
    active.cell = cell;
    active.original = text;
    place(cell, editor);
    if (typed) setText(cell, editor.value);
    else editor.value = text;
    editor.focus({ preventScroll: true });
    editor.setSelectionRange(selectionStart, selectionEnd);
  };

  const observer = new MutationObserver(() => {
    if (hovered && !hovered.isConnected) hovered = null;
    if (active && !active.editor.isConnected) followRow();
  });

  root.addEventListener("pointerover", pointerOver);
  root.addEventListener("focusin", focusIn);
  root.addEventListener("focusout", focusOut);
  root.addEventListener("input", input);
  observer.observe(root, { subtree: true, childList: true });

  return {
    position,
    commit: () => commit(),
    dispose() {
      root.removeEventListener("pointerover", pointerOver);
      root.removeEventListener("focusin", focusIn);
      root.removeEventListener("focusout", focusOut);
      root.removeEventListener("input", input);
      observer.disconnect();
    },
  };
}

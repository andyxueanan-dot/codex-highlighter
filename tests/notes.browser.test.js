"use strict";

const fs = require("fs");
const assert = require("node:assert/strict");
const { chromium } = require("playwright");

const script = fs.readFileSync(process.argv[2], "utf8");
const chromePath = process.argv[3];

const fixture = `<!doctype html>
<html><head><meta charset="utf-8"><title>Notes fixture</title></head>
<body>
  <div id="root">
    <main>
      <article data-message-id="m1">
        <p id="first">Alpha beta gamma delta, the first answer.</p>
        <div style="height:3200px"></div>
        <p id="far">Omega far paragraph near the bottom.</p>
      </article>
    </main>
    <textarea id="composer"></textarea>
  </div>
  <script>
    // Simulates an app that sends printable keys to its composer.
    window.shortcutHits = 0;
    document.addEventListener("keydown", (event) => {
      if (event.key.length === 1 && !event.ctrlKey) {
        window.shortcutHits += 1;
        document.getElementById("composer").focus();
      }
    });
  </script>
</body></html>`;

const api = (page, body, arg) => page.evaluate(body, arg);
const exported = (page) => api(page, () => JSON.parse(window.__CODEX_HIGHLIGHTER__.exportData()));
const hoverDisplay = (page) =>
  api(page, () => document.querySelector("#codex-highlighter-hover-host")?.style.display || "none");
const shadowClick = (page, selector) =>
  api(page, (selector) =>
    document.querySelector("#codex-highlighter-hover-host").shadowRoot.querySelector(selector).click(),
  selector);

async function highlight(page, selector, length, color) {
  await api(page, ({ selector, length }) => {
    const text = document.querySelector(selector).firstChild;
    const range = document.createRange();
    range.setStart(text, 0);
    range.setEnd(text, length);
    getSelection().removeAllRanges();
    getSelection().addRange(range);
    text.parentElement.dispatchEvent(new PointerEvent("pointerup", { bubbles: true }));
  }, { selector, length });
  await page.waitForFunction(
    () => document.querySelector("#codex-highlighter-toolbar-host")?.style.display === "block");
  await api(page, (color) => document.querySelector("#codex-highlighter-toolbar-host")
    .shadowRoot.querySelector(`button[data-color="${color}"]`).click(), color);
  await api(page, () => getSelection().removeAllRanges());
}

async function hover(page, selector, length) {
  const point = await api(page, ({ selector, length }) => {
    const text = document.querySelector(selector).firstChild;
    const range = document.createRange();
    range.setStart(text, 0);
    range.setEnd(text, length);
    const rect = range.getBoundingClientRect();
    return { x: rect.left + rect.width / 2, y: rect.top + rect.height / 2 };
  }, { selector, length });
  await page.mouse.move(point.x + 40, point.y + 60);
  await page.mouse.move(point.x, point.y);
  await page.waitForFunction(
    () => document.querySelector("#codex-highlighter-hover-host")?.style.display === "block");
}

async function openEditor(page) {
  await hover(page, "#first", 5);
  await shadowClick(page, "button.note");
  await page.waitForFunction(() => getComputedStyle(document.querySelector("#codex-highlighter-hover-host")
    .shadowRoot.querySelector(".editor")).display === "flex");
}

(async () => {
  const browser = await chromium.launch({ headless: true, executablePath: chromePath });
  const page = await browser.newPage({ viewport: { width: 1000, height: 700 } });
  try {
    await page.route("http://highlight.test/**", (route) =>
      route.fulfill({ contentType: "text/html", body: fixture }));
    await page.goto("http://highlight.test/");
    await page.addScriptTag({ content: script });

    await highlight(page, "#first", 5, "green");
    await page.waitForFunction(() => window.__CODEX_HIGHLIGHTER__.health().resolved === 1);
    const firstId = (await exported(page)).highlights[0].id;

    // The hover bar keeps delete first in DOM order and adds a note button.
    await hover(page, "#first", 5);
    const bar = await api(page, () => {
      const host = document.querySelector("#codex-highlighter-hover-host");
      const buttons = Array.from(host.shadowRoot.querySelectorAll(".bar button"));
      return { width: host.style.width, classes: buttons.map((button) => button.className) };
    });
    assert.equal(bar.width, "68px");
    assert.deepEqual(bar.classes, ["delete", "note"]);

    // Typing in the editor never reaches page shortcuts, and Ctrl+Enter saves.
    await openEditor(page);
    const note = "第一条笔记 why it matters";
    await page.keyboard.type(note);
    await page.keyboard.press("Enter");
    await page.keyboard.type("line two");
    await page.mouse.move(5, 650);
    await page.waitForTimeout(400);
    assert.equal(await hoverDisplay(page), "block", "Editor must stay open when the pointer leaves");
    const typing = await api(page, () => ({
      hits: window.shortcutHits,
      composerFocused: document.activeElement?.id === "composer",
      value: document.querySelector("#codex-highlighter-hover-host").shadowRoot.querySelector("textarea").value,
    }));
    assert.equal(typing.hits, 0, "Note typing leaked to page shortcuts");
    assert.equal(typing.composerFocused, false);
    assert.equal(typing.value, `${note}\nline two`);
    await page.keyboard.press("Control+Enter");
    assert.equal(await hoverDisplay(page), "none");
    let stored = (await exported(page)).highlights[0];
    assert.equal(stored.note, `${note}\nline two`);
    const revisionAfterSave = (await exported(page)).revision;

    // The saved note shows on hover; Escape cancels edits without saving.
    await hover(page, "#first", 5);
    const noteButton = await api(page, () => {
      const button = document.querySelector("#codex-highlighter-hover-host").shadowRoot.querySelector("button.note");
      return { hasNote: button.classList.contains("has-note"), title: button.title };
    });
    assert.equal(noteButton.hasNote, true);
    assert.ok(noteButton.title.includes("第一条笔记"));
    await shadowClick(page, "button.note");
    await page.keyboard.type(" unsaved");
    await page.keyboard.press("Escape");
    assert.equal(await hoverDisplay(page), "none");
    assert.equal((await exported(page)).highlights[0].note, `${note}\nline two`);
    assert.equal((await exported(page)).revision, revisionAfterSave, "Cancel must not change data");

    // Clearing the note and pressing Save removes the field.
    await openEditor(page);
    await page.keyboard.press("Control+A");
    await page.keyboard.press("Backspace");
    await shadowClick(page, "button.save");
    stored = (await exported(page)).highlights[0];
    assert.equal(Object.hasOwn(stored, "note"), false);

    // Imported notes are capped, blank notes dropped, and survive a round trip.
    const imported = await api(page, () => {
      const current = JSON.parse(window.__CODEX_HIGHLIGHTER__.exportData());
      current.revision += 1;
      current.updatedAt = Date.now() + 1000;
      current.highlights[0].note = "x".repeat(2500);
      current.highlights.push({ id: "blank", exact: "Omega", note: "   ", createdAt: 1 });
      current.highlights.push({ id: "elsewhere", exact: "Text from another conversation", createdAt: 2 });
      window.__CODEX_HIGHLIGHTER__.importData(JSON.stringify(current));
      return JSON.parse(window.__CODEX_HIGHLIGHTER__.exportData()).highlights;
    });
    assert.equal(imported[0].note.length, 2000);
    assert.equal(Object.hasOwn(imported.find((item) => item.id === "blank"), "note"), false);
    assert.equal(await api(page, (id) => window.__CODEX_HIGHLIGHTER__.setNote(id, "  "), firstId), true);
    assert.equal(Object.hasOwn((await exported(page)).highlights[0], "note"), false);

    // Reveal scrolls to an on-screen-able highlight and flashes it briefly.
    await highlight(page, "#far", 5, "purple");
    await page.waitForFunction(() => window.__CODEX_HIGHLIGHTER__.health().resolved >= 2);
    const farId = (await exported(page)).highlights.find((item) => item.exact === "Omega" && item.id !== "blank").id;
    await api(page, () => window.scrollTo(0, 0));
    await page.waitForFunction(() => window.scrollY === 0);
    assert.deepEqual(await api(page, (id) => window.__CODEX_HIGHLIGHTER__.reveal(id), farId),
      { found: true, exists: true });
    await page.waitForFunction(() => {
      const rect = document.querySelector("#far").getBoundingClientRect();
      return rect.top > 0 && rect.bottom < innerHeight;
    });
    assert.equal(await api(page, () => CSS.highlights.has("codex-study-highlight-focus")), true);
    await page.waitForFunction(() => !CSS.highlights.has("codex-study-highlight-focus"), null, { timeout: 4000 });
    assert.deepEqual(await api(page, () => window.__CODEX_HIGHLIGHTER__.reveal("elsewhere")),
      { found: false, exists: true });
    assert.deepEqual(await api(page, () => window.__CODEX_HIGHLIGHTER__.reveal("missing")),
      { found: false, exists: false });

    // Cleanup removes the keyboard guard along with the UI.
    await api(page, () => window.__CODEX_HIGHLIGHTER__.cleanup());
    await page.focus("#composer");
    await page.keyboard.type("ok");
    assert.equal(await api(page, () => window.shortcutHits), 2);

    process.stdout.write("PASS note editor, keyboard isolation, note persistence, reveal and focus flash\n");
  } finally {
    await browser.close();
  }
})().catch((error) => {
  process.stderr.write(`${error.stack || error}\n`);
  process.exitCode = 1;
});

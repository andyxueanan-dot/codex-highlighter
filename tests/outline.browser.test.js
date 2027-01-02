"use strict";

const fs = require("fs");
const assert = require("node:assert/strict");
const { chromium } = require("playwright");

const source = fs.readFileSync(process.argv[2], "utf8");
// The tray app passes its language in; test both.
const withLanguage = (lang) => `window.__CODEX_HIGHLIGHTER_LANG__ = "${lang}";\n${source}`;
const HAN = /[\u4e00-\u9fff]/;
const chromePath = process.argv[3];

const fixture = `<!doctype html>
<html><head><meta charset="utf-8"><title>Outline fixture</title></head>
<body>
  <div id="root">
    <main>
      <article data-message-id="m1">
        <p id="first">Alpha beta gamma delta, the first answer.</p>
        <div style="height:2400px"></div>
        <p id="second">Omega far paragraph near the bottom.</p>
      </article>
    </main>
  </div>
</body></html>`;

const api = (page, body, arg) => page.evaluate(body, arg);
const outline = (page, body, arg) => page.evaluate(({ body, arg }) => {
  const root = document.querySelector("#codex-highlighter-outline-host")?.shadowRoot;
  return new Function("host", "root", "arg", `return (${body})(host, root, arg);`)(
    document.querySelector("#codex-highlighter-outline-host"), root, arg);
}, { body: body.toString(), arg });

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

(async () => {
  const browser = await chromium.launch({ headless: true, executablePath: chromePath });
  const page = await browser.newPage({ viewport: { width: 1000, height: 700 } });
  try {
    await page.route("http://highlight.test/**", (route) =>
      route.fulfill({ contentType: "text/html", body: fixture }));
    await page.goto("http://highlight.test/");
    await page.addScriptTag({ content: withLanguage("zh") });

    // With no highlights the outline button stays hidden.
    assert.equal(await outline(page, (host) => host.style.display), "none");

    // Highlights out of document order still list in document order.
    await highlight(page, "#second", 5, "purple");
    await highlight(page, "#first", 5, "green");
    await page.waitForFunction(() => window.__CODEX_HIGHLIGHTER__.health().resolved === 2);
    await page.waitForFunction(() => document.querySelector("#codex-highlighter-outline-host")
      .shadowRoot.querySelector(".count").textContent === "2");
    assert.equal(await outline(page, (host) => host.style.display), "block");

    // A stored highlight that is not on this page is not listed.
    await api(page, () => {
      const current = JSON.parse(window.__CODEX_HIGHLIGHTER__.exportData());
      current.revision += 1;
      current.updatedAt = Date.now() + 1000;
      current.highlights.push({ id: "elsewhere", exact: "Text from another conversation", createdAt: 1 });
      window.__CODEX_HIGHLIGHTER__.importData(JSON.stringify(current));
    });
    await page.waitForTimeout(300);

    await outline(page, (host, root) => root.querySelector(".toggle").click());
    const opened = await outline(page, (host, root) => ({
      panel: getComputedStyle(root.querySelector(".panel")).display,
      title: root.querySelector(".title").textContent,
      items: Array.from(root.querySelectorAll(".item")).map((item) => ({
        color: item.dataset.color,
        text: item.querySelector(".text").textContent,
      })),
    }));
    assert.equal(opened.panel, "flex");
    assert.equal(opened.title, "本对话高亮（2）");
    assert.deepEqual(opened.items, [
      { color: "green", text: "Alpha" },
      { color: "purple", text: "Omega" },
    ]);

    // Notes show under their highlight, and stored text is never parsed as HTML.
    const firstId = await api(page, () => JSON.parse(window.__CODEX_HIGHLIGHTER__.exportData())
      .highlights.find((item) => item.exact === "Alpha").id);
    await api(page, (id) => window.__CODEX_HIGHLIGHTER__.setNote(id, "<b>bold</b> note"), firstId);
    const noted = await outline(page, (host, root) => ({
      note: root.querySelector(".item .note")?.textContent,
      tags: root.querySelectorAll(".item b").length,
    }));
    assert.equal(noted.note, "笔记：<b>bold</b> note");
    assert.equal(noted.tags, 0);

    // Color filter.
    await outline(page, (host, root) => root.querySelector('.chip[data-filter="purple"]').click());
    assert.deepEqual(await outline(page, (host, root) =>
      Array.from(root.querySelectorAll(".item")).map((item) => item.dataset.color)), ["purple"]);
    await outline(page, (host, root) => root.querySelector('.chip[data-filter="cyan"]').click());
    assert.equal(await outline(page, (host, root) => root.querySelector(".empty")?.textContent),
      "这个颜色还没有高亮");
    await outline(page, (host, root) => root.querySelector('.chip[data-filter="all"]').click());

    // Clicking an item scrolls to it and flashes it.
    await api(page, () => window.scrollTo(0, 0));
    await page.waitForFunction(() => window.scrollY === 0);
    await outline(page, (host, root) => root.querySelector('.item[data-color="purple"]').click());
    await page.waitForFunction(() => {
      const rect = document.querySelector("#second").getBoundingClientRect();
      return rect.top > 0 && rect.bottom < innerHeight;
    });
    assert.equal(await api(page, () => CSS.highlights.has("codex-study-highlight-focus")), true);

    // Clicks inside the panel never start a highlight or open the palette.
    assert.equal(await api(page, () =>
      document.querySelector("#codex-highlighter-toolbar-host")?.style.display || "none"), "none");

    // Escape closes the panel; the button stays.
    await page.keyboard.press("Escape");
    assert.equal(await outline(page, (host, root) => getComputedStyle(root.querySelector(".panel")).display), "none");
    assert.equal(await outline(page, (host) => host.style.display), "block");

    // Cleanup removes the outline with the rest of the UI.
    await api(page, () => window.__CODEX_HIGHLIGHTER__.cleanup());
    assert.equal(await api(page, () => Boolean(document.querySelector("#codex-highlighter-outline-host"))), false);

    // English UI: every label in the palette and the outline is English.
    const english = await browser.newPage({ viewport: { width: 1000, height: 700 } });
    await english.route("http://highlight.test/**", (route) =>
      route.fulfill({ contentType: "text/html", body: fixture }));
    await english.goto("http://highlight.test/");
    await english.addScriptTag({ content: withLanguage("en") });
    await highlight(english, "#first", 5, "yellow");
    await english.waitForFunction(() => window.__CODEX_HIGHLIGHTER__.health().resolved === 1);
    await outline(english, (host, root) => root.querySelector(".toggle").click());
    await outline(english, (host, root) => root.querySelector('.chip[data-filter="purple"]').click());
    const labels = await api(english, () => {
      const texts = [];
      for (const id of ["codex-highlighter-toolbar-host", "codex-highlighter-outline-host"]) {
        const root = document.getElementById(id).shadowRoot;
        texts.push(root.textContent);
        for (const node of root.querySelectorAll("[title], [aria-label], [placeholder]")) {
          texts.push(node.title || "", node.getAttribute("aria-label") || "", node.getAttribute("placeholder") || "");
        }
      }
      const outlineRoot = document.getElementById("codex-highlighter-outline-host").shadowRoot;
      return {
        texts,
        title: outlineRoot.querySelector(".title").textContent,
        empty: outlineRoot.querySelector(".empty")?.textContent,
        swatch: document.getElementById("codex-highlighter-toolbar-host").shadowRoot
          .querySelector('button[data-color="yellow"]').title,
      };
    });
    assert.equal(labels.title, "Highlights in this chat (1)");
    assert.equal(labels.empty, "No highlights in this color yet");
    assert.equal(labels.swatch, "Highlight yellow");
    const chinese = labels.texts.filter((text) => HAN.test(text));
    assert.deepEqual(chinese, [], "English UI still shows Chinese text");

    process.stdout.write("PASS outline lists this page's highlights in order, filters, reveals and cleans up\n");
  } finally {
    await browser.close();
  }
})().catch((error) => {
  process.stderr.write(`${error.stack || error}\n`);
  process.exitCode = 1;
});

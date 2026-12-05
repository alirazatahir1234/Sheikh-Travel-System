#!/usr/bin/env node
/** Export the 12-slide investor deck (../investor) to PDF via Playwright. */
import path from "path";
import { fileURLToPath } from "url";
import { chromium } from "playwright";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const dir = path.join(__dirname, "..", "investor");
const html = path.join(dir, "SheikhGo-Nexus-PreSeed-Deck.html");
const pdf = path.join(dir, "SheikhGo-Nexus-PreSeed-Deck.pdf");

// CHROMIUM_PATH lets you point at an already-installed Chromium/Chrome binary.
const browser = await chromium.launch(process.env.CHROMIUM_PATH ? { executablePath: process.env.CHROMIUM_PATH } : {});
const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
await page.goto(`file://${html}`, { waitUntil: "networkidle" });
await page.pdf({ path: pdf, width: "1280px", height: "720px", printBackground: true, preferCSSPageSize: true });
if (process.argv.includes("--png")) {
  const slides = await page.$$("section.slide");
  for (let i = 0; i < slides.length; i++) {
    await slides[i].screenshot({ path: path.join(process.argv[process.argv.indexOf("--png") + 1], `slide-${i + 1}.png`) });
  }
}
await browser.close();
console.log(`Wrote ${pdf}`);

(function () {
  "use strict";

  const $ = (s, el = document) => el.querySelector(s);
  const $$ = (s, el = document) => Array.from(el.querySelectorAll(s));
  const esc = (v) =>
    String(v ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

  const sections = window.SECTIONS || [];
  const projects = window.PROJECTS || [];
  const skillTitle = Object.fromEntries((window.SKILLS || []).map((s) => [s.id, s.title]));
  const filters = [{ id: "all", title: "Все" }, ...sections];

  /* ---------- Фильтр и сетка работ ---------- */
  const tabs = $("#tabs");
  const grid = $("#grid");

  tabs.innerHTML = filters
    .map((f) => {
      const n = f.id === "all" ? projects.length : projects.filter((p) => p.section === f.id).length;
      return `<button class="filter" role="tab" id="tab-${f.id}" aria-selected="false" data-filter="${f.id}">${esc(f.title)}<sup>${n}</sup></button>`;
    })
    .join("");

  function card(p) {
    const meta = [p.badge, p.engine].filter(Boolean).join(" · ");
    return `<a class="card" href="#case-${esc(p.id)}" data-id="${esc(p.id)}">
      <div class="card__media"><img src="${esc(p.cover)}" alt="${esc(p.title)}" loading="lazy"></div>
      <div class="card__body">
        <div><h3 class="card__title">${esc(p.title)}</h3><p class="card__meta">${esc(meta)}</p></div>
        <span class="card__arrow" aria-hidden="true">→</span>
      </div>
    </a>`;
  }

  function showFilter(id) {
    if (!filters.some((f) => f.id === id)) id = "all";
    $$(".filter", tabs).forEach((t) => t.setAttribute("aria-selected", String(t.dataset.filter === id)));
    const list = id === "all" ? projects : projects.filter((p) => p.section === id);
    const sec = sections.find((s) => s.id === id);
    grid.innerHTML = list.length ? list.map(card).join("") : `<p class="empty">${esc((sec && sec.empty) || "Скоро")}</p>`;
  }

  tabs.addEventListener("click", (e) => {
    const t = e.target.closest(".filter");
    if (!t) return;
    showFilter(t.dataset.filter);
    history.replaceState(null, "", t.dataset.filter === "all" ? "#works" : "#" + t.dataset.filter);
  });

  /* ---------- График: один ряд, столбцы от нуля ---------- */
  function chartBlock(c) {
    const W = 520, H = 250, padL = 30, padR = 6, padT = 30, padB = 26;
    const max = Math.max(...c.data.map((d) => d.value));
    const top = Math.ceil(max / 5) * 5;
    const cw = (W - padL - padR) / c.data.length;
    const bw = Math.max(6, cw - 8);
    const y = (v) => padT + (H - padT - padB) * (1 - v / top);
    let gridLines = "";
    for (let v = 0; v <= top; v += 5) {
      gridLines += `<line x1="${padL}" x2="${W - padR}" y1="${y(v)}" y2="${y(v)}" class="ch-grid"/>` +
        `<text x="${padL - 8}" y="${y(v) + 4}" class="ch-tick" text-anchor="end">${v}</text>`;
    }
    const bars = c.data.map((d, i) => {
      const x = padL + i * cw + (cw - bw) / 2;
      const y0 = y(0), y1 = y(d.value), r = Math.min(4, bw / 2, y0 - y1);
      const path = `M${x},${y0} V${y1 + r} Q${x},${y1} ${x + r},${y1} H${x + bw - r} Q${x + bw},${y1} ${x + bw},${y1 + r} V${y0} Z`;
      const tip = `Уровень ${d.label}${d.name ? " «" + d.name + "»" : ""}: ${d.value} ${c.unit}` + (d.dead != null ? `, тупиков ${d.dead}%` : "");
      return `<g class="ch-col" data-tip="${esc(tip)}">` +
        `<rect x="${padL + i * cw}" y="${padT - 24}" width="${cw}" height="${H - padT + 24}" class="ch-hit"/>` +
        `<path d="${path}" class="ch-bar"/>` +
        (d.note ? `<text x="${x + bw / 2}" y="${y1 - 8}" class="ch-note" text-anchor="middle">${esc(d.note)}</text>` : "") +
        `<text x="${x + bw / 2}" y="${H - 8}" class="ch-tick" text-anchor="middle">${esc(d.label)}</text></g>`;
    }).join("");
    const hasDead = c.data.some((d) => d.dead != null);
    const rows = c.data.map((d) => `<tr><td>${esc(d.label)}${d.name ? ". " + esc(d.name) : ""}</td><td>${d.value}</td>${hasDead ? `<td>${d.dead}%</td>` : ""}</tr>`).join("");
    return `<section class="case__block">
      <h3>${esc(c.title)}</h3>
      <div class="ch-wrap"><svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${esc(c.title)}">${gridLines}<line x1="${padL}" x2="${W - padR}" y1="${y(0)}" y2="${y(0)}" class="ch-base"/>${bars}</svg><div class="ch-tip" hidden></div></div>
      ${c.caption ? `<p class="ch-caption">${esc(c.caption)}</p>` : ""}
      <details class="ch-table"><summary>Таблица значений</summary><table><thead><tr><th>Уровень</th><th>Минимум ходов</th>${hasDead ? "<th>Тупики</th>" : ""}</tr></thead><tbody>${rows}</tbody></table></details>
    </section>`;
  }

  function wireChart(root) {
    $$(".ch-wrap", root).forEach((wrap) => {
      const tip = $(".ch-tip", wrap);
      $$(".ch-col", wrap).forEach((col) => {
        const show = () => {
          tip.textContent = col.dataset.tip;
          tip.hidden = false;
          const r = wrap.getBoundingClientRect();
          const cr = $(".ch-bar", col).getBoundingClientRect();
          const half = tip.offsetWidth / 2 + 4;
          tip.style.left = Math.min(Math.max(cr.left + cr.width / 2 - r.left, half), r.width - half) + "px";
          tip.style.top = Math.max(0, cr.top - r.top - tip.offsetHeight - 8) + "px";
          wrap.classList.add("is-hover");
          $$(".ch-col", wrap).forEach((c) => c.classList.toggle("is-on", c === col));
        };
        const hide = () => { tip.hidden = true; wrap.classList.remove("is-hover"); col.classList.remove("is-on"); };
        col.addEventListener("mouseenter", show);
        col.addEventListener("mouseleave", hide);
        col.addEventListener("click", show);
      });
    });
  }

  /* ---------- Страница кейса ---------- */
  const modal = $("#modal");
  const modalBody = $("#modalBody");
  const panel = $(".modal__panel", modal);
  let lastFocus = null;
  const list = (items) => `<ul class="list">${(items || []).map((t) => `<li>${esc(t)}</li>`).join("")}</ul>`;

  function openCase(id, push = true) {
    const p = projects.find((x) => x.id === id);
    if (!p) return false;
    lastFocus = document.activeElement;
    const facts = [
      ["Роль", p.role], ["Движок", p.engine], ["Платформа", p.platform],
      ["Жанр", p.genre], ["Команда", p.team], ["Год", p.year],
    ].filter((f) => f[1]);
    const tools = (p.tools || []).join(", ");
    const skills = (p.skills || []).map((s) => skillTitle[s] || s).join(", ");
    const links = (p.links || []).filter((l) => !p.youtube || l.url !== p.youtube);
    const showCover = p.section !== "3d";

    modalBody.innerHTML = `<div class="case">
      <p class="case__eyebrow">${esc(p.badge || "")}</p>
      <h2 class="case__title" id="modalTitle">${esc(p.title)}</h2>
      <p class="case__summary">${esc(p.summary)}</p>
      ${p.youtube ? `<a class="case__yt" href="${esc(p.youtube)}" target="_blank" rel="noopener"><span class="case__yt-play" aria-hidden="true"></span><span>Смотреть геймплей на YouTube</span></a>` : ""}
      ${facts.length ? `<dl class="case__facts">${facts.map(([k, v]) => `<div><dt>${esc(k)}</dt><dd>${esc(v)}</dd></div>`).join("")}</dl>` : ""}
      ${showCover ? `<div class="case__cover"><img src="${esc(p.cover)}" alt="${esc(p.title)}"></div>` : ""}
      ${p.metrics ? `<div class="case__metrics">${p.metrics.map((m) => `<div class="metric"><b>${esc(m.value)}</b><span>${esc(m.label)}</span></div>`).join("")}</div>` : ""}
      ${p.videoFile ? `<div class="case__video"><video src="${esc(p.videoFile)}" poster="${esc(p.cover)}" controls playsinline muted loop preload="metadata"></video></div>` : ""}
      ${p.problem ? `<section class="case__block"><h3>Задача</h3><p>${esc(p.problem)}</p></section>` : ""}
      ${p.solution ? `<section class="case__block"><h3>Решение</h3>${list(p.solution)}</section>` : ""}
      ${p.chart ? chartBlock(p.chart) : ""}
      ${(p.gallery || []).length ? `<div class="case__gallery${p.gallery.length > 1 ? " case__gallery--multi" : ""}">${p.gallery.map((g) => `<figure class="case__figure"><img src="${esc(g.src)}" alt="${esc(g.caption)}" loading="lazy"><figcaption>${esc(g.caption)}</figcaption></figure>`).join("")}</div>` : ""}
      ${p.contribution ? `<section class="case__block"><h3>Что я сделала</h3>${list(p.contribution)}</section>` : ""}
      ${p.learned ? `<section class="case__block"><h3>Выводы</h3><p>${esc(p.learned)}</p></section>` : ""}
      ${skills ? `<section class="case__block"><h3>Навыки</h3><p class="case__skills">${esc(skills)}</p></section>` : ""}
      ${tools ? `<section class="case__block"><h3>Инструменты</h3><p class="case__skills">${esc(tools)}</p></section>` : ""}
      ${links.length ? `<div class="case__links">${links.map((l) => `<a class="btn" href="${esc(l.url)}" target="_blank" rel="noopener">${esc(l.label)}</a>`).join("")}</div>` : ""}
    </div>`;
    wireChart(modalBody);
    modal.hidden = false;
    document.body.classList.add("is-locked");
    panel.scrollTop = 0;
    panel.focus();
    if (push) history.replaceState(null, "", "#case-" + p.id);
    return true;
  }

  function closeCase() {
    if (modal.hidden) return;
    modal.hidden = true;
    document.body.classList.remove("is-locked");
    const v = $("video", modalBody);
    if (v) v.pause();
    if (location.hash.startsWith("#case-")) history.replaceState(null, "", "#works");
    if (lastFocus) lastFocus.focus();
  }

  grid.addEventListener("click", (e) => {
    const c = e.target.closest(".card");
    if (!c) return;
    e.preventDefault();
    openCase(c.dataset.id);
  });
  modal.addEventListener("click", (e) => {
    if (e.target.closest("[data-close]")) closeCase();
  });
  document.addEventListener("keydown", (e) => {
    if (modal.hidden) return;
    if (e.key === "Escape") closeCase();
    if (e.key === "Tab") {
      const f = $$('a[href], button, video, summary, [tabindex]:not([tabindex="-1"])', panel);
      if (!f.length) return;
      const first = f[0], last = f[f.length - 1];
      if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
      else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
    }
  });

  /* ---------- Адрес: #case-id или #раздел ---------- */
  function route() {
    const h = location.hash.slice(1);
    if ($(".filter[aria-selected='true']", tabs) == null) showFilter("all");
    if (h.startsWith("case-") && projects.some((x) => x.id === h.slice(5))) {
      openCase(h.slice(5), false);
      return;
    }
    if (sections.some((s) => s.id === h)) {
      showFilter(h);
      $("#works").scrollIntoView();
    }
  }
  addEventListener("hashchange", route);
  route();

  /* ---------- Копирование контактов ---------- */
  $$("[data-copy]").forEach((btn) => {
    const label = btn.textContent;
    btn.addEventListener("click", async () => {
      const el = document.getElementById(btn.dataset.copy);
      try {
        await navigator.clipboard.writeText(el.textContent.trim());
        btn.textContent = "Скопировано";
      } catch {
        const r = document.createRange();
        r.selectNodeContents(el);
        const sel = getSelection();
        sel.removeAllRanges();
        sel.addRange(r);
        btn.textContent = "Выделено, нажмите Ctrl+C";
      }
      setTimeout(() => (btn.textContent = label), 2200);
    });
  });

  $("#year").textContent = new Date().getFullYear();
})();

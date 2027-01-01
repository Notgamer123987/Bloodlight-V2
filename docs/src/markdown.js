// Safe DOM-based Markdown renderer for untrusted GitHub release notes.
// Never uses innerHTML; strips raw HTML tags and only permits http/https links.

function isSafeLink(rawUrl) {
  try {
    const u = new URL(rawUrl);
    return u.protocol === "https:" || u.protocol === "http:";
  } catch {
    return false;
  }
}

function appendInline(parent, text) {
  // Match: [label](url), `code`, **bold**, *italic*
  const tokenRe = /\[([^\]]+)\]\(([^)\s]+)\)|`([^`]+)`|\*\*([^*]+)\*\*|\*([^*]+)\*/g;
  let lastIndex = 0;
  let match;

  while ((match = tokenRe.exec(text)) !== null) {
    if (match.index > lastIndex) {
      parent.appendChild(document.createTextNode(text.slice(lastIndex, match.index)));
    }

    if (match[1] !== undefined && match[2] !== undefined) {
      if (isSafeLink(match[2])) {
        const a = document.createElement("a");
        a.href = match[2];
        a.textContent = match[1];
        a.target = "_blank";
        a.rel = "noopener noreferrer";
        parent.appendChild(a);
      } else {
        parent.appendChild(document.createTextNode(match[1]));
      }
    } else if (match[3] !== undefined) {
      const code = document.createElement("code");
      code.textContent = match[3];
      parent.appendChild(code);
    } else if (match[4] !== undefined) {
      const strong = document.createElement("strong");
      strong.textContent = match[4];
      parent.appendChild(strong);
    } else if (match[5] !== undefined) {
      const em = document.createElement("em");
      em.textContent = match[5];
      parent.appendChild(em);
    }

    lastIndex = tokenRe.lastIndex;
  }

  if (lastIndex < text.length) {
    parent.appendChild(document.createTextNode(text.slice(lastIndex)));
  }
}

function isTableSeparator(line) {
  return /^\s*\|?[\s:|-]+\|[\s:|-]+\|?\s*$/.test(line) && line.includes("-");
}

function splitTableRow(line) {
  return line.trim().replace(/^\|/, "").replace(/\|$/, "").split("|").map((c) => c.trim());
}

export function renderMarkdownSafe(container, markdown) {
  container.replaceChildren();
  const clean = String(markdown || "").replace(/\r\n/g, "\n").trim();
  if (!clean) {
    const p = document.createElement("p");
    p.textContent = "No release notes provided for this version.";
    container.appendChild(p);
    return;
  }

  const lines = clean.split("\n");
  let listStack = []; // { level: number, ul: HTMLElement }

  const closeLists = () => {
    listStack = [];
  };

  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];

    // Skip blank lines
    if (!line.trim()) {
      closeLists();
      continue;
    }

    // Markdown table
    if (line.includes("|") && i + 1 < lines.length && isTableSeparator(lines[i + 1])) {
      closeLists();
      const wrap = document.createElement("div");
      wrap.className = "md-table-wrap";
      const table = document.createElement("table");
      const thead = document.createElement("thead");
      const headRow = document.createElement("tr");
      splitTableRow(line).forEach((cell) => {
        const th = document.createElement("th");
        appendInline(th, cell);
        headRow.appendChild(th);
      });
      thead.appendChild(headRow);
      table.appendChild(thead);

      const tbody = document.createElement("tbody");
      i += 2;
      while (i < lines.length && lines[i].includes("|") && lines[i].trim()) {
        const tr = document.createElement("tr");
        splitTableRow(lines[i]).forEach((cell) => {
          const td = document.createElement("td");
          appendInline(td, cell);
          tr.appendChild(td);
        });
        tbody.appendChild(tr);
        i++;
      }
      i--; // compensate loop increment
      table.appendChild(tbody);
      wrap.appendChild(table);
      container.appendChild(wrap);
      continue;
    }

    // Headings
    const hMatch = /^(#{1,4})\s+(.+)$/.exec(line);
    if (hMatch) {
      closeLists();
      const level = Math.min(4, hMatch[1].length + 1); // keep semantic hierarchy inside section
      const h = document.createElement(`h${level}`);
      appendInline(h, hMatch[2].trim());
      container.appendChild(h);
      continue;
    }

    // Bullet lists (with basic nesting)
    const liMatch = /^(\s*)[-*]\s+(.+)$/.exec(line);
    if (liMatch) {
      const indent = liMatch[1].length;
      const li = document.createElement("li");
      appendInline(li, liMatch[2].trim());

      while (listStack.length > 0 && listStack[listStack.length - 1].indent > indent) {
        listStack.pop();
      }
      if (listStack.length === 0 || listStack[listStack.length - 1].indent < indent) {
        const ul = document.createElement("ul");
        if (listStack.length > 0) {
          const parentUl = listStack[listStack.length - 1].ul;
          const lastLi = parentUl.lastElementChild || parentUl;
          lastLi.appendChild(ul);
        } else {
          container.appendChild(ul);
        }
        listStack.push({ indent, ul });
      }
      listStack[listStack.length - 1].ul.appendChild(li);
      continue;
    }

    // Fallback paragraph (strip any raw HTML tags as plain text safeguard)
    closeLists();
    const p = document.createElement("p");
    appendInline(p, line.trim());
    container.appendChild(p);
  }
}

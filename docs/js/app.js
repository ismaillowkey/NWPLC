const header = document.querySelector("header");
const navigation = document.getElementById("navigation");
const menu = document.getElementById("menu");
const filterInput = document.getElementById("filter");
const clearFilterBtn = document.getElementById("clear-filter");
const filterEmpty = document.getElementById("filter-empty");
const toc = document.getElementById("toc");
const pages = document.querySelectorAll("main article");
const links = navigation.querySelectorAll("a");
const detailGroups = navigation.querySelectorAll("details");

const csharpKeywords = new Set([
    "using", "var", "new", "await", "async", "if", "else", "try", "catch",
    "finally", "return", "foreach", "for", "while", "in", "out", "ref",
    "true", "false", "null", "void", "bool", "byte", "short", "ushort",
    "int", "uint", "long", "ulong", "float", "double", "string", "object"
]);

const tokenPattern = /(\/\/[^\n]*|"(?:\\.|[^"\\])*"|\b0x[0-9a-fA-F]+\b|\b\d+(?:\.\d+)?(?:u|U|l|L|f|F|ul|UL)?\b|\b[A-Za-z_][A-Za-z0-9_]*\b)/g;

function highlightCSharp(codeEl) {
    const source = codeEl.textContent;
    const fragment = document.createDocumentFragment();
    let lastIndex = 0;
    tokenPattern.lastIndex = 0;
    let match = tokenPattern.exec(source);

    while (match !== null) {
        if (match.index > lastIndex) {
            fragment.appendChild(document.createTextNode(source.slice(lastIndex, match.index)));
        }

        const token = match[0];
        let className = "";

        if (token.startsWith("//")) {
            className = "tok-com";
        } else if (token.startsWith("\"")) {
            className = "tok-str";
        } else if (token[0] >= "0" && token[0] <= "9") {
            className = "tok-num";
        } else if (csharpKeywords.has(token)) {
            className = "tok-kw";
        } else {
            const nextChar = source[tokenPattern.lastIndex];
            if (token[0] >= "A" && token[0] <= "Z") {
                if (nextChar === "(") {
                    className = "tok-fn";
                } else {
                    className = "tok-ty";
                }
            }
        }

        if (className !== "") {
            const span = document.createElement("span");
            span.className = className;
            span.textContent = token;
            fragment.appendChild(span);
        } else {
            fragment.appendChild(document.createTextNode(token));
        }

        lastIndex = tokenPattern.lastIndex;
        match = tokenPattern.exec(source);
    }

    if (lastIndex < source.length) {
        fragment.appendChild(document.createTextNode(source.slice(lastIndex)));
    }

    codeEl.textContent = "";
    codeEl.appendChild(fragment);
}

function buildToc(page) {
    const headings = page.querySelectorAll("h2");
    toc.textContent = "";

    if (headings.length < 2) {
        toc.hidden = true;
        return;
    }

    toc.hidden = false;
    const title = document.createElement("div");
    title.className = "toc-title";
    title.textContent = "On this page";
    toc.appendChild(title);

    for (let i = 0; i < headings.length; i++) {
        const heading = headings[i];
        const slug = heading.textContent
            .toLowerCase()
            .replace(/[^a-z0-9]+/g, "-")
            .replace(/^-|-$/g, "");
        heading.id = page.id + "-" + slug;

        const item = document.createElement("a");
        item.href = "#" + heading.id;
        item.textContent = heading.textContent;
        toc.appendChild(item);
    }
}

function toggleMenu(open) {
    navigation.classList.toggle("open", open);
    menu.setAttribute("aria-expanded", String(open));
}

function showPage() {
    const hashId = location.hash.slice(1);
    const target = document.getElementById(hashId);
    let page = null;
    if (target) {
        page = target.closest("article");
    }
    if (!page) {
        page = document.getElementById("introduction");
    }

    for (let i = 0; i < pages.length; i++) {
        pages[i].hidden = pages[i] !== page;
    }

    for (let i = 0; i < links.length; i++) {
        const link = links[i];
        if (link.hash === "#" + page.id) {
            link.setAttribute("aria-current", "location");
            const group = link.closest("details");
            if (group) {
                group.open = true;
                if (link.offsetTop < navigation.scrollTop ||
                    link.offsetTop + link.offsetHeight > navigation.scrollTop + navigation.clientHeight) {
                    navigation.scrollTop = link.offsetTop - 80;
                }
            }
        } else {
            link.removeAttribute("aria-current");
        }
    }

    buildToc(page);
    toggleMenu(false);

    const heading = page.querySelector("h1");
    document.title = heading.textContent + " - NWPLC";

    if (target && target.tagName === "H2") {
        target.scrollIntoView();
    } else {
        // Scroll to top so the eyebrow and page title are never clipped by the sticky header.
        window.scrollTo(0, 0);
        if (location.hash) {
            heading.focus({ preventScroll: true });
        }
    }
}

function applyFilter() {
    const query = filterInput.value.trim().toLowerCase();
    let visibleCount = 0;

    for (let i = 0; i < links.length; i++) {
        const link = links[i];
        if (query === "") {
            link.hidden = false;
            visibleCount++;
        } else {
            const matched = link.textContent.toLowerCase().includes(query);
            link.hidden = !matched;
            if (matched) {
                visibleCount++;
            }
        }
    }

    for (let i = 0; i < detailGroups.length; i++) {
        const group = detailGroups[i];
        const groupLinks = group.querySelectorAll("a");
        let anyVisible = false;
        for (let j = 0; j < groupLinks.length; j++) {
            if (!groupLinks[j].hidden) {
                anyVisible = true;
                break;
            }
        }

        const subheadings = group.querySelectorAll("h2");
        for (let j = 0; j < subheadings.length; j++) {
            subheadings[j].hidden = query !== "";
        }

        if (query === "") {
            group.hidden = false;
        } else {
            group.hidden = !anyVisible;
            if (anyVisible) {
                group.open = true;
            }
        }
    }

    const navGroups = navigation.querySelectorAll(".nav-group");
    for (let i = 0; i < navGroups.length; i++) {
        const navGroup = navGroups[i];
        const groupLinks = navGroup.querySelectorAll("a");
        let anyVisible = false;
        for (let j = 0; j < groupLinks.length; j++) {
            if (!groupLinks[j].hidden) {
                anyVisible = true;
                break;
            }
        }
        navGroup.hidden = query !== "" && !anyVisible;
    }

    filterEmpty.hidden = visibleCount > 0;
}

function updateHeaderBorder() {
    if (window.scrollY > 4) {
        header.classList.add("scrolled");
    } else {
        header.classList.remove("scrolled");
    }
}

menu.addEventListener("click", () => {
    toggleMenu(!navigation.classList.contains("open"));
});

filterInput.addEventListener("input", applyFilter);

clearFilterBtn.addEventListener("click", () => {
    filterInput.value = "";
    applyFilter();
    filterInput.focus();
});

window.addEventListener("scroll", updateHeaderBorder, { passive: true });

document.addEventListener("click", event => {
    const link = event.target.closest("a");
    if (link && link.hash && link.hash === location.hash) {
        event.preventDefault();
        showPage();
    } else if (!navigation.contains(event.target) && !menu.contains(event.target)) {
        toggleMenu(false);
    }
});

document.addEventListener("keydown", event => {
    if (event.key === "Escape") {
        if (navigation.classList.contains("open")) {
            toggleMenu(false);
            menu.focus();
        } else if (document.activeElement === filterInput && filterInput.value !== "") {
            filterInput.value = "";
            applyFilter();
        }
    } else if (event.key === "/" && document.activeElement.tagName !== "INPUT") {
        event.preventDefault();
        filterInput.focus();
    }
});

const figures = document.querySelectorAll("figure");
for (let i = 0; i < figures.length; i++) {
    const figure = figures[i];
    const caption = figure.querySelector("figcaption span");
    const code = figure.querySelector("code");
    if (caption && code && caption.textContent.trim().startsWith("C#")) {
        highlightCSharp(code);
    }
}

const copyButtons = document.querySelectorAll(".copy");
for (let i = 0; i < copyButtons.length; i++) {
    const button = copyButtons[i];
    let resetTimer;
    button.addEventListener("click", async () => {
        const code = button.closest("figure").querySelector("code");
        try {
            await navigator.clipboard.writeText(code.textContent);
            button.textContent = "Copied";
        } catch {
            const range = document.createRange();
            range.selectNodeContents(code);
            const selection = window.getSelection();
            selection.removeAllRanges();
            selection.addRange(range);
            button.textContent = "Press Ctrl+C";
        }
        clearTimeout(resetTimer);
        resetTimer = setTimeout(() => { button.textContent = "Copy"; }, 1800);
    });
}

document.documentElement.classList.add("enhanced");
window.addEventListener("hashchange", showPage);
updateHeaderBorder();
showPage();

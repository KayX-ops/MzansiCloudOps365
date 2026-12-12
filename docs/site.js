// Resolve project Pages links at runtime, so forks work without an embedded owner name.
if (location.hostname.endsWith(".github.io")) {
  const owner = location.hostname.split(".")[0];
  const project = location.pathname.split("/")[1] || location.hostname;
  for (const link of document.querySelectorAll("[data-repo]")) {
    const path = link.dataset.repo;
    link.href = "https://github.com/" + owner + "/" + project + (path ? "/blob/HEAD/" + path : "");
  }
} else if (location.protocol === "file:") {
  for (const link of document.querySelectorAll('[data-repo=""]')) {
    link.href = "../phase2/Api/Program.cs";
    link.title = "Open the application entry point";
  }
}

const profiles = document.getElementById("profiles");
if (profiles) {
  const { github, linkedin } = window.creatorProfiles || {};
  const addProfile = (label, url) => {
    const link = document.createElement("a");
    link.href = url;
    link.textContent = label + " ↗";
    link.rel = "noreferrer";
    profiles.append(link);
    profiles.hidden = false;
  };
  if (github && /^[a-z0-9](?:-?[a-z0-9]){0,38}$/i.test(github) && github.length <= 39)
    addProfile("GitHub", "https://github.com/" + github);
  if (linkedin && /^[\p{L}\p{N}_-]{1,100}$/u.test(linkedin))
    addProfile("LinkedIn", "https://www.linkedin.com/in/" + encodeURIComponent(linkedin) + "/");
}

const screens = {
  inventory: "Search the tenant’s recorded assets by name, location or type.",
  topology: "The highlighted route crosses a simulated WAN. Diagnostics checks both directions.",
  security: "The SOC dashboard separates application audits from lab observations and calculates response times.",
  login: "The Windows application authenticates synthetic users through ASP.NET Core Identity."
};
for (const button of document.querySelectorAll("[data-page]")) {
  button.addEventListener("click", () => {
    const page = button.dataset.page;
    const image = document.getElementById("screen");
    image.src = "images/" + page + ".png";
    image.alt = button.textContent + " in the QA application";
    document.getElementById("full").href = image.src;
    document.getElementById("caption").textContent = screens[page];
    for (const choice of document.querySelectorAll("[data-page]")) {
      choice.setAttribute("aria-pressed", String(choice === button));
    }
  });
}
const wire = document.getElementById("wire");
const route = document.getElementById("route");
if (wire && route) {
  const verdict = document.getElementById("verdict");
  const detail = document.getElementById("detail");
  const initial = [verdict.textContent,detail.textContent];
  let broken = false;
  let missing = false;
  function render() {
    wire.textContent = broken ? "Recover transit link" : "Fail transit link";
    route.textContent = missing ? "Restore return route" : "Remove return route";
    wire.setAttribute("aria-pressed", String(broken));
    route.setAttribute("aria-pressed", String(missing));
    const diagram = document.getElementById("diagram");
    diagram.classList.toggle("broken", broken);
    diagram.classList.toggle("missing", missing);
    const outcome = broken ? ["Request stopped", "The transit link is down. The router cannot reach the firewall’s next-hop address."]
      : missing ? ["Reply stopped", "The branch receives the request. The firewall has no route back to the campus subnet."] : initial;
    [verdict.textContent,detail.textContent] = outcome;
  }
  wire.onclick = () => { broken = !broken; render(); };
  route.onclick = () => { missing = !missing; render(); };
  document.getElementById("reset").onclick = () => { broken = false; missing = false; render(); };
}

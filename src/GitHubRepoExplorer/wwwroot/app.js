const searchForm = document.getElementById("searchForm");
const usernameInput = document.getElementById("usernameInput");
const sortSelect = document.getElementById("sortSelect");
const limitSelect = document.getElementById("limitSelect");
const searchBtn = document.getElementById("searchBtn");

const healthBadge = document.getElementById("healthBadge");
const totalUsersStat = document.getElementById("totalUsersStat");
const totalReposStat = document.getElementById("totalReposStat");

const loadingBanner = document.getElementById("loadingBanner");
const errorBanner = document.getElementById("errorBanner");
const saveBadge = document.getElementById("saveBadge");
const apiResultContainer = document.getElementById("apiResultContainer");
const userProfileCard = document.getElementById("userProfileCard");
const apiReposBody = document.getElementById("apiReposBody");

const dbUsersBody = document.getElementById("dbUsersBody");
const dbReposBody = document.getElementById("dbReposBody");
const refreshDbBtn = document.getElementById("refreshDbBtn");

const dbFilterForm = document.getElementById("dbFilterForm");
const filterUserInput = document.getElementById("filterUserInput");
const filterLanguageInput = document.getElementById("filterLanguageInput");
const filterSearchInput = document.getElementById("filterSearchInput");
const resetFilterBtn = document.getElementById("resetFilterBtn");

function escapeHtml(value) {
  if (value === null || value === undefined) return "";
  return String(value)
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}

function safeUrl(url) {
  if (!url) return null;
  if (url.startsWith("https://") || url.startsWith("http://")) {
    return url;
  }
  return null;
}

function formatDate(iso) {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return escapeHtml(iso);
  return d.toLocaleDateString("uk-UA");
}

function showError(message) {
  errorBanner.textContent = message;
  errorBanner.classList.remove("hidden");
}

function clearBanners() {
  errorBanner.classList.add("hidden");
  saveBadge.classList.add("hidden");
}

async function checkHealth() {
  try {
    const resp = await fetch("/api/health");
    if (!resp.ok) throw new Error();
    healthBadge.textContent = "Онлайн";
    healthBadge.className = "badge badge-ok";
  } catch {
    healthBadge.textContent = "Недоступний";
    healthBadge.className = "badge badge-err";
  }
}

async function performSearch(username, sort, limit) {
  clearBanners();
  loadingBanner.classList.remove("hidden");
  searchBtn.disabled = true;

  try {
    const params = new URLSearchParams({ username, sort, limit: String(limit) });
    const resp = await fetch(`/api/search?${params.toString()}`);
    const data = await resp.json();

    if (!resp.ok) {
      apiResultContainer.classList.add("hidden");
      showError(`Помилка (${resp.status} ${data.code || ""}): ${data.error || "Невідома помилка"}`);
      return;
    }

    renderApiResult(data);
    await loadDatabaseState();
  } catch {
    showError("Не вдалося виконати запит до локального сервера.");
  } finally {
    loadingBanner.classList.add("hidden");
    searchBtn.disabled = false;
  }
}

function renderApiResult(data) {
  const { user, repositories, saveResult, emptyReposNotice } = data;
  const userStatus = saveResult.userCreated ? "новий запис користувача" : "користувача оновлено";

  saveBadge.textContent =
    `Збережено в SQLite (${userStatus}): додано нових репозиторіїв — ${saveResult.reposInserted}, ` +
    `оновлено існуючих — ${saveResult.reposUpdated} (дублікати не створюються).`;
  saveBadge.classList.remove("hidden");

  const profileUrl = safeUrl(user.html_url);
  const avatarUrl = safeUrl(user.avatar_url);

  userProfileCard.innerHTML = `
    ${avatarUrl ? `<img class="avatar" src="${escapeHtml(avatarUrl)}" alt="${escapeHtml(user.login)}" />` : ""}
    <div class="profile-meta">
      <h3>
        ${escapeHtml(user.name || user.login)}
        <span class="hint">@${escapeHtml(user.login)}</span>
      </h3>
      <p>${escapeHtml(user.bio || "Опис профілю відсутній")}</p>
      <div class="profile-badges">
        <span>Локація: <strong>${escapeHtml(user.location || "—")}</strong></span>
        <span>Підписники: <strong>${user.followers}</strong></span>
        <span>Публічних репо: <strong>${user.public_repos}</strong></span>
        ${profileUrl ? `<a href="${escapeHtml(profileUrl)}" target="_blank" rel="noopener noreferrer">Відкрити на GitHub ↗</a>` : ""}
      </div>
    </div>
  `;

  if (repositories.length === 0) {
    apiReposBody.innerHTML = `<tr><td colspan="5" class="empty-cell">${escapeHtml(emptyReposNotice || "Репозиторіїв не знайдено.")}</td></tr>`;
  } else {
    apiReposBody.innerHTML = repositories
      .map((repo) => {
        const repoUrl = safeUrl(repo.html_url);
        const nameHtml = repoUrl
          ? `<a href="${escapeHtml(repoUrl)}" target="_blank" rel="noopener noreferrer">${escapeHtml(repo.name)}</a>`
          : escapeHtml(repo.name);
        return `
          <tr>
            <td><strong>${nameHtml}</strong><br /><span class="hint">${escapeHtml(repo.description || "")}</span></td>
            <td>${escapeHtml(repo.language || "—")}</td>
            <td>⭐ ${repo.stargazers_count}</td>
            <td>🍴 ${repo.forks_count}</td>
            <td>${formatDate(repo.updated_at)}</td>
          </tr>
        `;
      })
      .join("");
  }

  apiResultContainer.classList.remove("hidden");
}

async function loadDatabaseState() {
  await Promise.all([loadDbSummary(), loadDbRepositories()]);
}

async function loadDbSummary() {
  const resp = await fetch("/api/db/summary");
  if (!resp.ok) return;
  const data = await resp.json();

  totalUsersStat.textContent = String(data.totalUsers);
  totalReposStat.textContent = String(data.totalRepos);

  if (!data.users || data.users.length === 0) {
    dbUsersBody.innerHTML = `<tr><td colspan="8" class="empty-cell">У БД ще немає збережених користувачів. Виконайте пошук вище.</td></tr>`;
    return;
  }

  dbUsersBody.innerHTML = data.users
    .map((u) => {
      const url = safeUrl(u.htmlUrl);
      const loginHtml = url
        ? `<a href="${escapeHtml(url)}" target="_blank" rel="noopener noreferrer">${escapeHtml(u.login)}</a>`
        : escapeHtml(u.login);
      return `
        <tr>
          <td>${u.id}</td>
          <td><strong>${loginHtml}</strong></td>
          <td>${escapeHtml(u.name || "—")}</td>
          <td>${escapeHtml(u.location || "—")}</td>
          <td>${u.followers}</td>
          <td><strong>${u.savedReposCount}</strong></td>
          <td>⭐ ${u.totalStars}</td>
          <td class="actions-cell">
            <button type="button" class="btn btn-secondary btn-sm filter-user-btn" data-login="${escapeHtml(u.login)}">Фільтр</button>
            <button type="button" class="btn btn-danger btn-sm delete-user-btn" data-id="${u.id}" data-login="${escapeHtml(u.login)}">Видалити</button>
          </td>
        </tr>
      `;
    })
    .join("");
}

async function loadDbRepositories() {
  const params = new URLSearchParams();
  if (filterUserInput.value.trim()) params.set("user", filterUserInput.value.trim());
  if (filterLanguageInput.value.trim()) params.set("language", filterLanguageInput.value.trim());
  if (filterSearchInput.value.trim()) params.set("search", filterSearchInput.value.trim());

  const query = params.toString();
  const resp = await fetch(`/api/db/repos${query ? `?${query}` : ""}`);
  if (!resp.ok) return;
  const data = await resp.json();

  if (!data.repositories || data.repositories.length === 0) {
    dbReposBody.innerHTML = `<tr><td colspan="6" class="empty-cell">Немає репозиторіїв за заданими критеріями.</td></tr>`;
    return;
  }

  dbReposBody.innerHTML = data.repositories
    .map((r) => {
      const repoUrl = safeUrl(r.htmlUrl);
      const repoHtml = repoUrl
        ? `<a href="${escapeHtml(repoUrl)}" target="_blank" rel="noopener noreferrer">${escapeHtml(r.name)}</a>`
        : escapeHtml(r.name);
      return `
        <tr>
          <td><strong>${escapeHtml(r.ownerLogin)}</strong>${r.ownerName ? `<br /><span class="hint">${escapeHtml(r.ownerName)}</span>` : ""}</td>
          <td><strong>${repoHtml}</strong></td>
          <td>${escapeHtml(r.description || "—")}</td>
          <td>${escapeHtml(r.language || "—")}</td>
          <td>⭐ ${r.stars}</td>
          <td>🍴 ${r.forks}</td>
        </tr>
      `;
    })
    .join("");
}

searchForm.addEventListener("submit", async (e) => {
  e.preventDefault();
  const username = usernameInput.value.trim();
  if (!username) {
    showError("Введіть GitHub username.");
    return;
  }
  await performSearch(username, sortSelect.value, Number(limitSelect.value));
});

document.querySelectorAll(".chip").forEach((chip) => {
  chip.addEventListener("click", () => {
    const user = chip.getAttribute("data-user") || "";
    usernameInput.value = user;
    performSearch(user, sortSelect.value, Number(limitSelect.value));
  });
});

refreshDbBtn.addEventListener("click", () => loadDatabaseState());

dbFilterForm.addEventListener("submit", async (e) => {
  e.preventDefault();
  await loadDbRepositories();
});

resetFilterBtn.addEventListener("click", async () => {
  filterUserInput.value = "";
  filterLanguageInput.value = "";
  filterSearchInput.value = "";
  await loadDbRepositories();
});

dbUsersBody.addEventListener("click", async (e) => {
  const filterBtn = e.target.closest(".filter-user-btn");
  if (filterBtn) {
    filterUserInput.value = filterBtn.getAttribute("data-login") || "";
    await loadDbRepositories();
    return;
  }

  const deleteBtn = e.target.closest(".delete-user-btn");
  if (deleteBtn) {
    const id = deleteBtn.getAttribute("data-id");
    const login = deleteBtn.getAttribute("data-login");
    const resp = await fetch(`/api/db/users/${id}`, { method: "DELETE" });
    if (resp.ok) {
      if (filterUserInput.value.trim().toLowerCase() === (login || "").toLowerCase()) {
        filterUserInput.value = "";
      }
      await loadDatabaseState();
    } else {
      const err = await resp.json();
      showError(err.error || "Не вдалося видалити користувача.");
    }
  }
});

checkHealth();
loadDatabaseState();

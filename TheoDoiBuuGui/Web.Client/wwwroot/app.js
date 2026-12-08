const cfg = window.APP_CONFIG || {
  trackingApiUrl: "http://localhost:5001",
  notificationHubUrl: "http://localhost:5002/hubs/tracking"
};

const apiUrl = cfg.trackingApiUrl.replace(/\/$/, "");
const hubUrl = cfg.notificationHubUrl;

// Tabs
document.querySelectorAll(".tab-btn").forEach(btn => {
  btn.addEventListener("click", () => {
    document.querySelectorAll(".tab-btn").forEach(b => b.classList.remove("active"));
    document.querySelectorAll(".tab-panel").forEach(p => p.classList.remove("active"));
    btn.classList.add("active");
    document.getElementById(`tab-${btn.dataset.tab}`).classList.add("active");
    if (btn.dataset.tab === "operator") {
      loadRecentShipments();
    }
  });
});

// SignalR Setup
const statusEl = document.getElementById("signalrStatus");
const feedEl = document.getElementById("realtimeFeed");
let hubConnection = null;

function setSignalRStatus(state, text) {
  statusEl.innerHTML = `<span class="dot ${state}"></span><span>${text}</span>`;
}

async function initSignalR() {
  if (typeof signalR === "undefined") {
    setSignalRStatus("offline", "Không tải được thư viện SignalR");
    return;
  }

  hubConnection = new signalR.HubConnectionBuilder()
    .withUrl(hubUrl)
    .withAutomaticReconnect()
    .build();

  hubConnection.on("ShipmentStatusChanged", evt => {
    prependRealtimeEvent(evt);
    const currentLookup = document.getElementById("lookupCode").value.trim().toUpperCase();
    if (currentLookup && currentLookup === evt.trackingCode.toUpperCase()) {
      lookupShipment(evt.trackingCode);
    }
  });

  hubConnection.onreconnecting(() => setSignalRStatus("reconnecting", "Đang kết nối lại SignalR..."));
  hubConnection.onreconnected(() => setSignalRStatus("online", "Đã kết nối SignalR"));
  hubConnection.onclose(() => setSignalRStatus("offline", "Mất kết nối SignalR"));

  try {
    await hubConnection.start();
    setSignalRStatus("online", "Đã kết nối SignalR");
  } catch (err) {
    setSignalRStatus("offline", "Chưa kết nối được Notification Service");
    console.warn("SignalR start error:", err);
  }
}

function prependRealtimeEvent(evt) {
  if (feedEl.querySelector(".empty-state")) {
    feedEl.innerHTML = "";
  }

  const time = new Date(evt.timestamp).toLocaleString("vi-VN");
  const item = document.createElement("div");
  item.className = "feed-item";
  item.innerHTML = `
    <div><strong>${escapeHtml(evt.trackingCode)}</strong> ·
      <span class="badge ${evt.previousStatus}">${evt.previousStatus}</span> →
      <span class="badge ${evt.newStatus}">${evt.newStatus}</span>
    </div>
    <div>Vị trí: <strong>${escapeHtml(evt.location)}</strong> | Người nhận: ${escapeHtml(evt.receiverName)}</div>
    ${evt.note ? `<div>Ghi chú: ${escapeHtml(evt.note)}</div>` : ""}
    <div class="time">${time}</div>
  `;
  feedEl.prepend(item);
}

// Customer Lookup
async function lookupShipment(code) {
  const feedback = document.getElementById("lookupFeedback");
  const summaryEl = document.getElementById("shipmentSummary");
  const timelineEl = document.getElementById("historyTimeline");

  const trimmed = (code || "").trim();
  if (!trimmed) {
    setFeedback(feedback, "Vui lòng nhập mã bưu gửi.", false);
    return;
  }

  try {
    const res = await fetch(`${apiUrl}/shipments/${encodeURIComponent(trimmed)}/history`);
    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      setFeedback(feedback, err.error || `Không tìm thấy bưu gửi '${trimmed}'.`, false);
      summaryEl.innerHTML = `<div class="empty-state">Không có dữ liệu.</div>`;
      timelineEl.innerHTML = "";
      return;
    }

    const data = await res.json();
    const s = data.shipment;
    setFeedback(feedback, `Đã tải hành trình của ${s.trackingCode}.`, true);

    summaryEl.innerHTML = `
      <div class="summary-box">
        <div><strong>Mã bưu gửi:</strong> ${escapeHtml(s.trackingCode)}
          <span class="badge ${s.currentStatus}">${s.currentStatus}</span>
        </div>
        <div><strong>Người gửi:</strong> ${escapeHtml(s.senderName)} → <strong>Người nhận:</strong> ${escapeHtml(s.receiverName)}</div>
        <div><strong>Vị trí hiện tại:</strong> ${escapeHtml(s.currentLocation)}</div>
        <div><strong>Cập nhật lúc:</strong> ${new Date(s.updatedAt).toLocaleString("vi-VN")}</div>
      </div>
    `;

    timelineEl.innerHTML = data.history.map(h => `
      <li>
        <div class="time">${new Date(h.timestamp).toLocaleString("vi-VN")}</div>
        <div><span class="badge ${h.status}">${h.status}</span></div>
        <div class="loc">${escapeHtml(h.location)}</div>
        ${h.note ? `<div class="note">${escapeHtml(h.note)}</div>` : ""}
      </li>
    `).join("");
  } catch (err) {
    setFeedback(feedback, `Lỗi kết nối Tracking API: ${err.message}`, false);
  }
}

document.getElementById("btnLookup").addEventListener("click", () => {
  lookupShipment(document.getElementById("lookupCode").value);
});

document.getElementById("btnSubscribeOne").addEventListener("click", async () => {
  const code = document.getElementById("lookupCode").value.trim();
  const feedback = document.getElementById("lookupFeedback");
  if (!code) return setFeedback(feedback, "Nhập mã bưu gửi trước khi đăng ký.", false);
  if (!hubConnection || hubConnection.state !== signalR.HubConnectionState.Connected) {
    return setFeedback(feedback, "SignalR chưa kết nối.", false);
  }
  await hubConnection.invoke("SubscribeToShipment", code);
  setFeedback(feedback, `Đã bật thông báo real-time cho mã ${code.toUpperCase()}.`, true);
});

document.getElementById("btnSubscribeAll").addEventListener("click", async () => {
  const feedback = document.getElementById("lookupFeedback");
  if (!hubConnection || hubConnection.state !== signalR.HubConnectionState.Connected) {
    return setFeedback(feedback, "SignalR chưa kết nối.", false);
  }
  await hubConnection.invoke("SubscribeAll");
  setFeedback(feedback, "Đã bật thông báo real-time cho TẤT CẢ bưu gửi.", true);
});

document.getElementById("btnClearFeed").addEventListener("click", () => {
  feedEl.innerHTML = `<div class="empty-state">Đã xóa danh sách thông báo.</div>`;
});

// Operator: Create Shipment
document.getElementById("createForm").addEventListener("submit", async e => {
  e.preventDefault();
  const feedback = document.getElementById("createFeedback");
  const payload = {
    senderName: document.getElementById("senderName").value.trim(),
    receiverName: document.getElementById("receiverName").value.trim(),
    initialLocation: document.getElementById("initialLocation").value.trim() || null,
    note: document.getElementById("createNote").value.trim() || null
  };

  try {
    const res = await fetch(`${apiUrl}/shipments`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload)
    });
    const data = await res.json();
    if (!res.ok) return setFeedback(feedback, data.error || "Tạo bưu gửi thất bại.", false);

    setFeedback(feedback, `Đã tạo bưu gửi thành công! Mã theo dõi: ${data.trackingCode}`, true);
    document.getElementById("updateCode").value = data.trackingCode;
    document.getElementById("lookupCode").value = data.trackingCode;
    e.target.reset();
    loadRecentShipments();
  } catch (err) {
    setFeedback(feedback, `Lỗi kết nối: ${err.message}`, false);
  }
});

// Operator: Update Shipment Event
document.getElementById("updateForm").addEventListener("submit", async e => {
  e.preventDefault();
  const feedback = document.getElementById("updateFeedback");
  const code = document.getElementById("updateCode").value.trim();
  const payload = {
    status: document.getElementById("updateStatus").value,
    location: document.getElementById("updateLocation").value.trim(),
    note: document.getElementById("updateNote").value.trim() || null
  };

  try {
    const res = await fetch(`${apiUrl}/shipments/${encodeURIComponent(code)}/events`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload)
    });
    const data = await res.json();
    if (!res.ok) return setFeedback(feedback, data.error || "Cập nhật thất bại.", false);

    setFeedback(feedback, `Đã cập nhật ${data.trackingCode} → ${data.status} tại '${data.location}'.`, true);
    document.getElementById("updateNote").value = "";
    loadRecentShipments();
  } catch (err) {
    setFeedback(feedback, `Lỗi kết nối: ${err.message}`, false);
  }
});

// Operator: List Recent Shipments
async function loadRecentShipments() {
  const tbody = document.getElementById("shipmentsTableBody");
  try {
    const res = await fetch(`${apiUrl}/shipments`);
    const list = await res.json();
    if (!Array.isArray(list) || list.length === 0) {
      tbody.innerHTML = `<tr><td colspan="5" class="empty-state">Chưa có bưu gửi nào.</td></tr>`;
      return;
    }

    tbody.innerHTML = list.map(s => `
      <tr data-code="${escapeHtml(s.trackingCode)}">
        <td><strong>${escapeHtml(s.trackingCode)}</strong></td>
        <td>${escapeHtml(s.senderName)} → ${escapeHtml(s.receiverName)}</td>
        <td><span class="badge ${s.currentStatus}">${s.currentStatus}</span></td>
        <td>${escapeHtml(s.currentLocation)}</td>
        <td>${new Date(s.updatedAt).toLocaleString("vi-VN")}</td>
      </tr>
    `).join("");

    tbody.querySelectorAll("tr[data-code]").forEach(row => {
      row.addEventListener("click", () => {
        const code = row.dataset.code;
        document.getElementById("updateCode").value = code;
        document.getElementById("lookupCode").value = code;
      });
    });
  } catch (err) {
    tbody.innerHTML = `<tr><td colspan="5" class="empty-state">Lỗi tải danh sách: ${escapeHtml(err.message)}</td></tr>`;
  }
}

document.getElementById("btnRefreshList").addEventListener("click", loadRecentShipments);

function setFeedback(el, msg, ok) {
  el.textContent = msg;
  el.className = `feedback ${ok ? "ok" : "err"}`;
}

function escapeHtml(str) {
  return String(str ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
}

initSignalR();

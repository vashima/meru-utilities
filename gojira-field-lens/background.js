chrome.tabs.onUpdated.addListener((tabId, changeInfo, tab) => {
  if (changeInfo.status !== "complete") return;
  if (!tab.url) return;
  if (!tab.url.includes("atlassian.net/jira/settings/automation")) return;

  chrome.scripting.executeScript({
    target: { tabId },
    files: ["content.js"]
  }).catch(() => {}); // silently ignore if already injected

  chrome.scripting.insertCSS({
    target: { tabId },
    files: ["popup.css"]
  }).catch(() => {});
});

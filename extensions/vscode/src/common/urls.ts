/**
 * The endpoint directory is writable by any process of the user, so the names and URLs it yields are
 * untrusted. The extension only opens http(s) URLs that point at this machine.
 */

export function isLoopbackHost(host: string): boolean {
  const h = host.toLowerCase().replace(/^\[|\]$/g, "");
  return h === "localhost" || h.endsWith(".localhost") || h === "::1" || /^127(\.\d{1,3}){3}$/.test(h);
}

export function isSafeUrl(url: string | null | undefined): url is string {
  if (!url) {
    return false;
  }
  try {
    const parsed = new URL(url);
    return (parsed.protocol === "https:" || parsed.protocol === "http:") && isLoopbackHost(parsed.hostname);
  } catch {
    return false;
  }
}

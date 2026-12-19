/** What a webview knows about a message event, reduced to what the sender check needs. */
export interface MessageSender {
  /** The event's `source` is the window's parent frame. */
  readonly fromParentFrame: boolean;
  /** The event's `origin`. */
  readonly origin: string;
  /** The origin of the frame that hosts the webview, where the browser tells us (`location.ancestorOrigins[0]`). */
  readonly hostOrigin: string | undefined;
}

/**
 * True when a message may be trusted as coming from the extension host's frame.
 *
 * VS Code relays host messages through its own frames, so `event.source` is not always `window.parent` (it is not in current
 * versions). The origin is the reliable signal: it must equal the origin of the frame that hosts the webview. Only where the
 * browser does not report that origin does the check fall back to the sender being the parent frame.
 */
export function isFromHost(sender: MessageSender): boolean {
  return sender.hostOrigin === undefined ? sender.fromParentFrame : sender.origin === sender.hostOrigin;
}

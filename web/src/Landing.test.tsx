import { describe, expect, it } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import { LandingPage, SIGN_IN_MESSAGES, SignInPage, messageFor } from "./pages/Landing";

const noSignIn = () => Promise.resolve();

describe("landing page", () => {
  const html = renderToStaticMarkup(<LandingPage />);

  it("links to the sign-in page instead of signing in on the page", () => {
    expect(html).toContain('href="/signin"');
    expect(html).not.toContain("<button");
  });

  it("explains Penzy: the tagline, seven levels, three habits and privacy", () => {
    expect(html).toContain("Don&#x27;t let money control you.");
    expect(html.match(/class="level-number"/g)).toHaveLength(7);
    expect(html).toContain("32,000 pts");
    expect(html).toContain("Pause before you buy");
    expect(html).toContain("Your money stays yours");
    expect(html).toContain("not financial advice");
  });

  it("draws the road illustration with seven stops and a description", () => {
    expect(html).toContain('role="img"');
    expect(html).toContain("<title");
    expect(html).not.toContain("NaN");
  });
});

describe("sign-in page", () => {
  it("shows a positive message and the sign-in button", () => {
    const today = new Date(2026, 11, 18);
    const html = renderToStaticMarkup(<SignInPage onSignIn={noSignIn} today={today} />);
    expect(html).toContain(messageFor(today).title.replace("'", "&#x27;"));
    expect(html).toContain("Sign in or create an account");
    expect(html).toContain('href="/"');
    expect(html).not.toContain('class="note"');
  });

  it("says when a friend invited you, and shows a sign-in error", () => {
    const html = renderToStaticMarkup(<SignInPage onSignIn={noSignIn} inviting signInError="AADSTS1234 - Correlation ID: x" />);
    expect(html).toContain("A friend invited you");
    expect(html).toContain("AADSTS1234");
    expect(html).not.toContain("Correlation ID");
  });

  it("keeps one message all day and changes it from day to day", () => {
    expect(messageFor(new Date(2026, 0, 5, 1))).toBe(messageFor(new Date(2026, 0, 5, 23)));
    const week = Array.from({ length: SIGN_IN_MESSAGES.length }, (_, i) => messageFor(new Date(2026, 0, 1 + i)).title);
    expect(new Set(week).size).toBe(SIGN_IN_MESSAGES.length);
  });
});

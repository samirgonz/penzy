import { expect, it } from "vitest";
import { match } from "./router";

it("matches path patterns", () => {
  expect(match("/circle/:userId", "/circle/abc")).toEqual({ userId: "abc" });
  expect(match("/invite/:code", "/invite/K7P2QX9MZA/")).toEqual({ code: "K7P2QX9MZA" });
  expect(match("/circle/:userId", "/circle")).toBeNull();
  expect(match("/circle/:userId", "/urges/abc")).toBeNull();
});

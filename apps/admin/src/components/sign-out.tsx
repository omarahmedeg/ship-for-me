"use client";

import { LogOut } from "lucide-react";
import { Button } from "@shipforme/ui";

export function SignOutButton() {
  return (
    <Button
      variant="ghost"
      size="sm"
      className="w-full justify-start"
      onClick={async () => {
        await fetch("/api/auth/logout", { method: "POST" });
        window.location.href = "/login";
      }}
    >
      <LogOut className="size-4" aria-hidden />Sign out
    </Button>
  );
}

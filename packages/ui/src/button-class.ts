import { cva, type VariantProps } from "class-variance-authority";
import { cn } from "./cn";

// Kept out of the "use client" module so Server Components can style links like buttons.
export const buttonVariants = cva(
  "inline-flex items-center justify-center gap-2 whitespace-nowrap rounded-xl text-sm font-semibold transition-colors disabled:pointer-events-none disabled:opacity-50 select-none",
  {
    variants: {
      variant: {
        primary: "bg-brand-600 text-white shadow-sm hover:bg-brand-700 active:bg-brand-700",
        accent: "bg-accent-500 text-white shadow-sm hover:bg-accent-600",
        secondary: "border border-line bg-surface text-ink hover:bg-canvas",
        ghost: "text-ink-soft hover:bg-brand-50 hover:text-ink",
        danger: "bg-danger-600 text-white hover:bg-red-700",
        link: "h-auto p-0 text-brand-600 underline-offset-4 hover:underline",
      },
      size: { sm: "h-8 px-3", md: "h-10 px-4", lg: "h-12 px-6 text-base", icon: "h-10 w-10" },
    },
    defaultVariants: { variant: "primary", size: "md" },
  },
);

export function buttonClass({ className, ...variants }: VariantProps<typeof buttonVariants> & { className?: string } = {}) {
  return cn(buttonVariants(variants), className);
}

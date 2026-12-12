export default function AuthLayout({ children }: { children: React.ReactNode }) {
  return (
    <div className="bg-gradient-to-b from-brand-50/70 to-canvas">
      <div className="container-page flex min-h-[calc(100dvh-8rem)] items-center justify-center py-10">
        <div className="w-full max-w-md">{children}</div>
      </div>
    </div>
  );
}

import React from 'react';

interface AuthCardProps {
  title: string;
  description: React.ReactNode;
  children?: React.ReactNode;
}

/** The white card of the signed-out pages. */
export function AuthCard({ title, description, children }: AuthCardProps) {
  return (
    <section
      aria-labelledby="auth-heading"
      className="w-full max-w-[446px] overflow-hidden rounded-[18px] bg-white px-7 pt-9 pb-8 text-left shadow-[0_24px_60px_-14px_rgba(6,2,18,0.65)] sm:px-9 sm:pt-10 sm:pb-9"
    >
      <h2
        id="auth-heading"
        className="text-[28px] font-extrabold tracking-[-0.03em] text-[#111318] sm:text-[30px]"
      >
        {title}
      </h2>
      <p className="mt-2 text-[14px] leading-relaxed break-words text-[#606573]">{description}</p>
      {children && <div className="mt-6">{children}</div>}
    </section>
  );
}

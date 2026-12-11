interface UserAvatarProps {
  name: string;
  photoDataUrl: string | null;
  /** Size and text size classes. */
  className?: string;
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return 'U';
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase();
}

/** The user's photo, or their initials without one. Always shown next to the name. */
export function UserAvatar({
  name,
  photoDataUrl,
  className = 'h-9 w-9 text-[13px]',
}: UserAvatarProps) {
  if (photoDataUrl) {
    return (
      <img
        src={photoDataUrl}
        alt=""
        className={`shrink-0 rounded-full object-cover ring-2 ring-[#7C5CFF]/40 ${className}`}
      />
    );
  }
  return (
    <span
      aria-hidden="true"
      className={`flex shrink-0 items-center justify-center rounded-full bg-gradient-to-br from-[#6366F1] to-[#8B5CF6] font-bold text-white ring-2 ring-[#7C5CFF]/35 ${className}`}
    >
      {getInitials(name)}
    </span>
  );
}

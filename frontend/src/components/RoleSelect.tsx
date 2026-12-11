import { useEffect, useRef, useState } from 'react';
import { AnimatePresence, motion } from 'motion/react';
import { Check, ChevronDown, Search } from 'lucide-react';
import { SOFTWARE_ROLES } from '../data/roles';

interface RoleSelectProps {
  id: string;
  value: string;
  onChange: (role: string) => void;
  placeholder?: string;
  excludeRole?: string;
  allowClear?: boolean;
  error?: boolean;
}

/** Searchable list of software roles. `excludeRole` hides the role already picked in the other box. */
export function RoleSelect({
  id,
  value,
  onChange,
  placeholder = 'Select a software role',
  excludeRole,
  allowClear = false,
  error = false,
}: RoleSelectProps) {
  const [open, setOpen] = useState(false);
  const [search, setSearch] = useState('');
  const containerRef = useRef<HTMLDivElement>(null);
  const searchInputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (!open) return;
    const handleOutside = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false);
        setSearch('');
      }
    };
    const handleEscape = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        setOpen(false);
        setSearch('');
      }
    };
    document.addEventListener('mousedown', handleOutside);
    document.addEventListener('keydown', handleEscape);
    return () => {
      document.removeEventListener('mousedown', handleOutside);
      document.removeEventListener('keydown', handleEscape);
    };
  }, [open]);

  useEffect(() => {
    if (open) {
      window.setTimeout(() => searchInputRef.current?.focus(), 20);
    }
  }, [open]);

  const filtered = SOFTWARE_ROLES.filter((role) => {
    if (excludeRole && role.label === excludeRole) return false;
    if (!search.trim()) return true;
    const q = search.trim().toLowerCase();
    return role.label.toLowerCase().includes(q) || role.category.toLowerCase().includes(q);
  });

  const handleSelect = (roleLabel: string) => {
    onChange(roleLabel);
    setOpen(false);
    setSearch('');
  };

  return (
    <div ref={containerRef} className="relative">
      <button
        id={id}
        type="button"
        aria-haspopup="listbox"
        aria-expanded={open}
        onClick={() => setOpen((prev) => !prev)}
        className={`flex h-[44px] w-full cursor-pointer items-center justify-between gap-2 rounded-[9px] border bg-white px-3.5 text-left text-[14px] transition-all duration-150 focus-visible:outline-none focus-visible:ring-2 ${
          error
            ? 'border-[#DC2626] focus-visible:border-[#DC2626] focus-visible:ring-[#DC2626]/15'
            : open
              ? 'border-[#5B45F5] ring-2 ring-[#5B45F5]/15'
              : 'border-[#D8DCE6] hover:border-[#BFC6D4] focus-visible:border-[#5B45F5] focus-visible:ring-[#5B45F5]/15'
        }`}
      >
        <span className={`truncate ${value ? 'font-medium text-[#14171F]' : 'text-[#989EAC]'}`}>
          {value || placeholder}
        </span>
        <ChevronDown
          className={`h-4 w-4 shrink-0 text-[#6F7689] transition-transform duration-150 ${
            open ? 'rotate-180 text-[#5B45F5]' : ''
          }`}
          aria-hidden="true"
        />
      </button>

      <AnimatePresence>
        {open && (
          <motion.div
            initial={{ opacity: 0, y: 4, scale: 0.99 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: 3, scale: 0.99 }}
            transition={{ duration: 0.14, ease: [0.16, 1, 0.3, 1] }}
            role="listbox"
            aria-labelledby={id}
            className="absolute left-0 right-0 z-30 mt-1.5 overflow-hidden rounded-[11px] border border-[#DFE3EC] bg-white shadow-[0_18px_40px_-12px_rgba(15,23,42,0.24)]"
          >
            <div className="flex items-center gap-2 border-b border-[#ECEEF4] px-3 py-2">
              <Search className="h-3.5 w-3.5 shrink-0 text-[#8A91A3]" />
              <input
                ref={searchInputRef}
                type="text"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Search software roles..."
                className="w-full bg-transparent text-[13px] text-[#14171F] placeholder:text-[#989EAC] focus:outline-none"
              />
            </div>

            <div className="max-h-[224px] overflow-y-auto py-1">
              {allowClear && value && !search.trim() && (
                <button
                  type="button"
                  role="option"
                  aria-selected={false}
                  onClick={() => handleSelect('')}
                  className="flex w-full cursor-pointer items-center justify-between px-3.5 py-2 text-left text-[13px] text-[#6B7284] transition-colors hover:bg-[#F8F9FC]"
                >
                  <span>None (optional)</span>
                </button>
              )}

              {filtered.length > 0 ? (
                filtered.map((role) => {
                  const isSelected = value === role.label;
                  return (
                    <button
                      key={role.id}
                      type="button"
                      role="option"
                      aria-selected={isSelected}
                      onClick={() => handleSelect(role.label)}
                      className={`flex w-full cursor-pointer items-center justify-between gap-2 px-3.5 py-2 text-left transition-colors ${
                        isSelected
                          ? 'bg-[#F3F1FF] text-[#4B35E5]'
                          : 'text-[#181C26] hover:bg-[#F8F9FC]'
                      }`}
                    >
                      <div className="min-w-0">
                        <p className={`truncate text-[13.5px] ${isSelected ? 'font-semibold' : 'font-medium'}`}>
                          {role.label}
                        </p>
                        <p className="truncate text-[11px] text-[#838A9C]">{role.category}</p>
                      </div>
                      {isSelected && <Check className="h-4 w-4 shrink-0 text-[#5B45F5]" />}
                    </button>
                  );
                })
              ) : (
                <p className="px-3.5 py-3 text-[12.5px] text-[#7A8193]">
                  No matching software roles found.
                </p>
              )}
            </div>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}

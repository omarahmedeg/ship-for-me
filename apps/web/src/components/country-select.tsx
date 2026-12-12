"use client";

import { forwardRef, useMemo } from "react";
import { useLocale } from "next-intl";
import { Select } from "@shipforme/ui";
import { COUNTRY_CODES, countryName } from "@/lib/format";

export const CountrySelect = forwardRef<HTMLSelectElement, React.SelectHTMLAttributes<HTMLSelectElement> & { placeholder?: string; allowAny?: boolean }>(
  ({ placeholder, allowAny, ...props }, ref) => {
    const locale = useLocale();
    const options = useMemo(() => {
      const [top, rest] = [COUNTRY_CODES.slice(0, 8), COUNTRY_CODES.slice(8)];
      const sorted = [...rest].sort((a, b) => countryName(a, locale).localeCompare(countryName(b, locale), locale));
      return [...top, ...sorted].map((code) => ({ code, name: countryName(code, locale) }));
    }, [locale]);
    return (
      <Select ref={ref} {...props}>
        <option value="">{placeholder ?? (allowAny ? "—" : "")}</option>
        {options.map((o) => (
          <option key={o.code} value={o.code}>{o.name}</option>
        ))}
      </Select>
    );
  },
);
CountrySelect.displayName = "CountrySelect";

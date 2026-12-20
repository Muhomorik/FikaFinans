import { PageFrame } from "@/components/page-frame";

/** Shared frame for `/pipeline` and every step page below it, so each page is only its own content. */
export default function PipelineLayout({ children }: { children: React.ReactNode }) {
  return <PageFrame>{children}</PageFrame>;
}

import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(10);

export default function PortfolioConstructorPage() {
  return <StepPlaceholder step={getStep(10)} />;
}

import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(8);

export default function RecommenderPage() {
  return <StepPlaceholder step={getStep(8)} />;
}

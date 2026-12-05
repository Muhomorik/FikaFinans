import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(6);

export default function CatalystTaggerPage() {
  return <StepPlaceholder step={getStep(6)} />;
}

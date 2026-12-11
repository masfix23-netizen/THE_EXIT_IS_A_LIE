namespace FindTheExit
{
    /// <summary>The chair in front of the Supervisor's desk: press E to sit down for your performance review.</summary>
    public class ReviewChair : Interactable
    {
        protected override bool SupervisorNotices => false;

        protected override void Use()
        {
            var review = PerformanceReview.Instance;
            if (review == null || !review.TrySit(transform)) Dialogue.Say("A chair for visitors. I'd rather not.");
        }
    }
}

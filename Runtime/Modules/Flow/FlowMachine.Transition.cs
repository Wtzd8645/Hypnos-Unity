using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Flow
{
    public sealed partial class FlowMachine
    {
        private static bool IsAssertion(Exception error)
        {
            return error is UnityEngine.Assertions.AssertionException
                || (error is AggregateException aggregate && aggregate.InnerExceptions.Any(IsAssertion));
        }

        private static Exception GetFailure(List<Exception> errors)
        {
            if (errors.Count == 0)
            {
                return null;
            }
            return errors.Count == 1 ? errors[0] : new AggregateException(errors);
        }

        private async UniTask TransitionAsync(Node targetNode, FlowEntry origin, Node fallbackNode)
        {
            isTransitioning = true;
            List<Exception> errors = new List<Exception>();
            while (await MoveAsync(targetNode, origin, errors) is Node unreachedNode)
            {
                if (isEnded)
                {
                    return;
                }

                // Exit errors cannot divert a move to the failure root, so only its entry could have failed.
                if (unreachedNode == failureNode)
                {
                    await ExitAsync(default, errors);
                    if (!isEnded)
                    {
                        End(errors);
                        completion.TrySetException(new AggregateException(errors));
                    }
                    return;
                }

                targetNode = fallbackNode;
                fallbackNode = failureNode;
            }
            isTransitioning = false;
        }

        // Return the intended target when an exit error aborts the move, but the failed node on entry
        // so we can detect a failed entry into the failure state even when targeting its descendant.
        private async UniTask<Node> MoveAsync(Node targetNode, FlowEntry origin, List<Exception> errors)
        {
            int common = 0;
            while (common < path.Count && common < targetNode.Path.Length
                && path[common].HasEntered && path[common].Node == targetNode.Path[common])
            {
                common++;
            }

            updateCount = common;
            while (path.Count > common)
            {
                int previousCount = errors.Count;
                await ExitAsync(targetNode.Definition.Id, errors);
                if (isEnded || (errors.Count > previousCount && targetNode != failureNode))
                {
                    return targetNode;
                }
            }

            FlowEntry entry = new FlowEntry(origin.SourceId, origin.SignalId, GetFailure(errors));
            for (int i = common; i < targetNode.Path.Length; i++)
            {
                Activation current = new Activation(targetNode.Path[i]);
                path.Add(current);
                try
                {
                    await current.Node.State.EnterAsync(entry, current.Cancellation.BeginCall());
                }
                catch (Exception error)
                {
                    HandleErrors(new[] { error }, errors);
                    return current.Node;
                }
                finally
                {
                    current.Cancellation.FinishCall();
                }
                if (isEnded)
                {
                    return current.Node;
                }
                current.HasEntered = true;
                updateCount++;
            }
            return null;
        }

        private async UniTask ExitAsync(FlowStateId targetId, List<Exception> errors)
        {
            Activation current = path[path.Count - 1];
            HandleErrors(current.Cancellation.Cancel(), errors);
            if (isEnded)
            {
                return;
            }
            try
            {
                await current.Node.State.ExitAsync(targetId, exitCancellation.BeginCall());
            }
            catch (Exception error)
            {
                HandleErrors(new[] { error }, errors);
            }
            finally
            {
                exitCancellation.FinishCall();
            }
            if (!isEnded)
            {
                path.RemoveAt(path.Count - 1);
            }
        }

        private void HandleErrors(IReadOnlyList<Exception> failures, List<Exception> errors)
        {
            if (failures.Count == 0)
            {
                return;
            }

            if (isEnded)
            {
                foreach (Exception error in failures)
                {
                    if (!(error is OperationCanceledException))
                    {
                        NotifyFailure(error, errors);
                    }
                }
                return;
            }

            errors.AddRange(failures);
            // A failure handler may dispose the flow. Preserve any assertion before notifying it.
            if (failures.Any(IsAssertion))
            {
                EndWithFailure(errors);
            }
            foreach (Exception error in failures)
            {
                if (!IsAssertion(error))
                {
                    NotifyFailure(error, errors);
                }
            }
        }

        private void EndWithFailure(List<Exception> errors)
        {
            End(errors);
            completion.TrySetException(GetFailure(errors));
        }

        private void NotifyFailure(Exception error, List<Exception> errors)
        {
            try
            {
                onFailure(error);
            }
            catch (Exception handlerError)
            {
                if (!isEnded && IsAssertion(handlerError))
                {
                    errors.Add(handlerError);
                    EndWithFailure(errors);
                    return;
                }

                // UniTask treats cancellation as a canceled task and suppresses its notification by default.
                Exception publishedError = handlerError is OperationCanceledException
                    ? new AggregateException(handlerError)
                    : handlerError;
                UniTask.FromException(publishedError).Forget();
            }
        }
    }
}

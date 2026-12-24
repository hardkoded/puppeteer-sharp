---
title: "PuppeteerSharp.Locators"
description: "Auto-waiting locators for finding and acting on elements."
editUrl: false
sidebar:
  label: "PuppeteerSharp.Locators"
---

[API reference](/api/)

Auto-waiting locators for finding and acting on elements.

## Classes

| Type | Summary |
| --- | --- |
| [Locator](/api/PuppeteerSharp.Locators/Locator/) | Locators describe a strategy of locating elements and performing an action on them. If the action fails because the element is not ready for the action, the whole operation is retried. Various preconditions for a successful action are checked automatically. If the operation times out or is canceled, the error of the last failed attempt, if any, is available as the inner exception of the thrown exception. |
| [LocatorActionOptions](/api/PuppeteerSharp.Locators/LocatorActionOptions/) | Options for locator actions. |
| [LocatorClickOptions](/api/PuppeteerSharp.Locators/LocatorClickOptions/) | Options for locator click actions. |
| [LocatorFillOptions](/api/PuppeteerSharp.Locators/LocatorFillOptions/) | Options for locator fill actions. |
| [LocatorScrollOptions](/api/PuppeteerSharp.Locators/LocatorScrollOptions/) | Options for locator scroll actions. |

## Enums

| Type | Summary |
| --- | --- |
| [VisibilityOption](/api/PuppeteerSharp.Locators/VisibilityOption/) | Visibility option for locator operations. |

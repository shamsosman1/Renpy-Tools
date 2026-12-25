package io.github.shamsosman1.renpytools;

import android.content.Context;
import android.content.res.ColorStateList;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.TextView;

/** The few pieces that all screens and the panel over the game are made of. */
final class Ui {

    static final int TEXT = 0xFFF2F4F7, DIM = 0xFFB4BCC8, GREEN = 0xFF1F7A4D, LIGHT_GREEN = 0xFF9FE0BD, CARD = 0xFF1D232D, KEY = 0xFF2C3748, WARN = 0xFFFFC27A;

    static int dp(Context context, float value) {
        return Math.round(value * context.getResources().getDisplayMetrics().density);
    }

    static GradientDrawable box(Context context, int color, float radius) {
        GradientDrawable box = new GradientDrawable();
        box.setColor(color);
        box.setCornerRadius(dp(context, radius));
        return box;
    }

    static TextView text(Context context, CharSequence text, float size, int color) {
        TextView view = new TextView(context);
        view.setText(Lang.t(text.toString()));
        view.setTextSize(size);
        view.setTextColor(color);
        // Texts that stay English begin on the right too.
        if (Lang.rtl()) view.setTextAlignment(View.TEXT_ALIGNMENT_VIEW_START);
        return view;
    }

    static TextView bold(TextView view) {
        view.setTypeface(Typeface.DEFAULT_BOLD);
        return view;
    }

    static void press(View view, int color, Runnable action) {
        view.setBackground(new RippleDrawable(ColorStateList.valueOf(0x40FFFFFF), box(view.getContext(), color, 8), null));
        view.setClickable(true);
        view.setFocusable(true);
        view.setOnClickListener(v -> action.run());
    }

    static TextView button(Context context, String label, int color, Runnable action) {
        TextView view = text(context, label, 15, TEXT);
        view.setTextAlignment(View.TEXT_ALIGNMENT_CENTER);
        view.setGravity(Gravity.CENTER);
        view.setMinHeight(dp(context, 44));
        view.setMinWidth(dp(context, 48));
        view.setPadding(dp(context, 12), dp(context, 6), dp(context, 12), dp(context, 6));
        press(view, color, action);
        // So that screen readers say it is a button.
        view.setAccessibilityDelegate(new View.AccessibilityDelegate() {
            @Override
            public void onInitializeAccessibilityNodeInfo(View host, android.view.accessibility.AccessibilityNodeInfo info) {
                super.onInitializeAccessibilityNodeInfo(host, info);
                info.setClassName("android.widget.Button");
            }
        });
        return view;
    }

    static void enable(View view, boolean on) {
        view.setEnabled(on);
        view.setAlpha(on ? 1 : 0.4f);
    }

    /** Puts its children next to each other and starts a new line when one is full. */
    static final class Flow extends ViewGroup {
        private final int gap;

        Flow(Context context) {
            super(context);
            gap = dp(context, 6);
        }

        @Override
        protected void onMeasure(int width, int height) {
            int full = MeasureSpec.getSize(width);
            int sides = getPaddingLeft() + getPaddingRight();
            int most = MeasureSpec.getMode(width) == MeasureSpec.UNSPECIFIED ? Integer.MAX_VALUE : full - sides;
            int[] size = arrange(most, false);
            setMeasuredDimension(MeasureSpec.getMode(width) == MeasureSpec.EXACTLY ? full : size[0] + sides,
                    size[1] + getPaddingTop() + getPaddingBottom());
        }

        @Override
        protected void onLayout(boolean changed, int l, int t, int r, int b) {
            arrange(r - l - getPaddingLeft() - getPaddingRight(), true);
        }

        private int[] arrange(int most, boolean place) {
            int x = 0, y = 0, line = 0, widest = 0;
            for (int i = 0; i < getChildCount(); i++) {
                View child = getChildAt(i);
                if (!place) {
                    child.measure(most == Integer.MAX_VALUE ? MeasureSpec.makeMeasureSpec(0, MeasureSpec.UNSPECIFIED)
                            : MeasureSpec.makeMeasureSpec(most, MeasureSpec.AT_MOST), MeasureSpec.makeMeasureSpec(0, MeasureSpec.UNSPECIFIED));
                }
                int w = child.getMeasuredWidth(), h = child.getMeasuredHeight();
                if (x > 0 && x + w > most) {
                    x = 0;
                    y += line + gap;
                    line = 0;
                }
                int left = getPaddingLeft() + (getLayoutDirection() == LAYOUT_DIRECTION_RTL ? most - x - w : x);
                if (place) child.layout(left, getPaddingTop() + y, left + w, getPaddingTop() + y + h);
                x += w + gap;
                widest = Math.max(widest, x - gap);
                line = Math.max(line, h);
            }
            return new int[]{widest, y + line};
        }
    }
}
